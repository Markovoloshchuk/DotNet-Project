using System.Diagnostics;
using System.Text;
using OpenTelemetry.Context.Propagation;
using RabbitMQ.Client;

namespace Platform.ServiceDefaults.Messaging;

public static class RabbitMqTraceContext
{
    private static readonly TextMapPropagator Propagator =
        new TraceContextPropagator();

    /// <summary>
    /// Captures the current Activity context using the
    /// OpenTelemetry W3C TraceContext propagator.
    /// </summary>
    public static string? CaptureCurrentTraceParent()
    {
        var activity = Activity.Current;

        if (activity is null)
        {
            return null;
        }

        var carrier = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);

        Propagator.Inject(
            new PropagationContext(
                activity.Context,
                default),
            carrier,
            static (dictionary, key, value) =>
                dictionary[key] = value);

        return carrier.TryGetValue(
            "traceparent",
            out var traceParent)
                ? traceParent
                : null;
    }

    /// <summary>
    /// Starts a Producer Activity as a child of the original
    /// Catalog Activity stored in the Outbox.
    /// </summary>
    public static Activity? StartProducerActivity(
        string? parentTraceParent,
        string destination)
    {
        var parentContext = ParseTraceParent(
            parentTraceParent);

        var activity = MessagingTelemetry.ActivitySource.StartActivity(
            $"{destination} publish",
            ActivityKind.Producer,
            parentContext);

        activity?.SetTag(
            "messaging.system",
            "rabbitmq");

        activity?.SetTag(
            "messaging.destination.name",
            destination);

        return activity;
    }

    /// <summary>
    /// Creates RabbitMQ headers containing the current
    /// Producer Activity context.
    ///
    /// If no Producer Activity was created due to sampling,
    /// the original Outbox trace context is propagated instead.
    /// </summary>
    public static Dictionary<string, object?> CreateMessageHeaders(
        string? fallbackTraceParent)
    {
        var fallbackContext = ParseTraceParent(
            fallbackTraceParent);

        var contextToInject =
            Activity.Current?.Context ?? fallbackContext;

        var carrier = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);

        Propagator.Inject(
            new PropagationContext(
                contextToInject,
                default),
            carrier,
            static (dictionary, key, value) =>
                dictionary[key] = value);

        var headers = new Dictionary<string, object?>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var item in carrier)
        {
            // RabbitMQ transports the header value as bytes.
            headers[item.Key] =
                Encoding.UTF8.GetBytes(item.Value);
        }

        return headers;
    }

    /// <summary>
    /// Extracts W3C trace context from RabbitMQ message headers
    /// and starts a Consumer Activity.
    /// </summary>
    public static Activity? StartConsumerActivity(
        IReadOnlyBasicProperties properties,
        string destination)
    {
        ArgumentNullException.ThrowIfNull(properties);

        var headers = properties.Headers
            ?? new Dictionary<string, object?>();

        var extractedContext = Propagator.Extract(
            default,
            headers,
            GetHeaderValues);

        var activity = MessagingTelemetry.ActivitySource.StartActivity(
            $"{destination} process",
            ActivityKind.Consumer,
            extractedContext.ActivityContext);

        activity?.SetTag(
            "messaging.system",
            "rabbitmq");

        activity?.SetTag(
            "messaging.destination.name",
            destination);

        activity?.SetTag(
            "messaging.message.id",
            properties.MessageId);

        return activity;
    }

    private static ActivityContext ParseTraceParent(
        string? traceParent)
    {
        if (string.IsNullOrWhiteSpace(traceParent))
        {
            return default;
        }

        return ActivityContext.TryParse(
            traceParent,
            traceState: null,
            isRemote: true,
            out var parentContext)
                ? parentContext
                : default;
    }

    private static IEnumerable<string> GetHeaderValues(
        IDictionary<string, object?> headers,
        string key)
    {
        if (!headers.TryGetValue(key, out var value)
            || value is null)
        {
            return Array.Empty<string>();
        }

        return value switch
        {
            byte[] bytes =>
                new[] { Encoding.UTF8.GetString(bytes) },

            ReadOnlyMemory<byte> memory =>
                new[] { Encoding.UTF8.GetString(memory.Span) },

            string text =>
                new[] { text },

            _ =>
                Array.Empty<string>()
        };
    }
}
namespace Catalog.Dal.Persistence;

public sealed class OutboxMessage
{
    public Guid EventId { get; private set; }

    public string EventType { get; private set; } = string.Empty;

    public string CorrelationId { get; private set; } = string.Empty;

    public string Payload { get; private set; } = string.Empty;

    public DateTime OccurredAtUtc { get; private set; }

    public string? TraceParent { get; private set; }

    public DateTime? ProcessedAtUtc { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTime? NextAttemptAtUtc { get; private set; }

    public string? LastError { get; private set; }

    private OutboxMessage()
    {
        // Required by EF Core.
    }

    public OutboxMessage(
        Guid eventId,
        string eventType,
        string correlationId,
        string payload,
        DateTime occurredAtUtc,
        string? traceParent = null)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException(
                "Event ID cannot be empty.",
                nameof(eventId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);

        if (traceParent is { Length: > 128 })
        {
            throw new ArgumentException(
                "TraceParent cannot exceed 128 characters.",
                nameof(traceParent));
        }

        EventId = eventId;
        EventType = eventType;
        CorrelationId = correlationId;
        Payload = payload;
        OccurredAtUtc = EnsureUtc(occurredAtUtc);

        TraceParent = string.IsNullOrWhiteSpace(traceParent)
            ? null
            : traceParent;

        AttemptCount = 0;
    }

    public void MarkProcessed(DateTime processedAtUtc)
    {
        ProcessedAtUtc = EnsureUtc(processedAtUtc);

        NextAttemptAtUtc = null;
        LastError = null;
    }

    public void RegisterFailure(
        string error,
        DateTime failureAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);

        // The message remains pending.
        ProcessedAtUtc = null;

        AttemptCount++;

        LastError = error.Length <= 4000
            ? error
            : error[..4000];

        // Exponential retry delay, capped at 60 seconds.
        var delaySeconds = Math.Min(
            Math.Pow(2, Math.Min(AttemptCount, 6)),
            60);

        NextAttemptAtUtc = EnsureUtc(failureAtUtc)
            .AddSeconds(delaySeconds);
    }

    private static DateTime EnsureUtc(DateTime value)
    {
        return value.Kind == DateTimeKind.Utc
            ? value
            : value.ToUniversalTime();
    }
}
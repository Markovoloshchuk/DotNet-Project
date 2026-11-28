using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Platform.ServiceDefaults.Messaging;

public abstract class RabbitMqConsumerBackgroundService
    : BackgroundService
{
    private const ushort PrefetchCount = 10;

    private const int MaxRetryCount = 3;

    private const string RetryHeaderName = "x-retry-count";

    private readonly IConnection _connection;

    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ILogger _logger;

    // Protect the publisher channel if consumer dispatch
    // concurrency is increased in the future.
    private readonly SemaphoreSlim _retryPublisherSemaphore = new(1, 1);

    protected RabbitMqConsumerBackgroundService(
        IConnection connection,
        IServiceScopeFactory scopeFactory,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(logger);

        _connection = connection;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected abstract string QueueName { get; }

    protected abstract Task HandleMessageAsync(
        CatalogProductChangedMessage message,
        string eventType,
        IServiceProvider scopedServices,
        CancellationToken cancellationToken);

    protected abstract bool IsTransient(Exception exception);

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Starting RabbitMQ consumer for queue {QueueName}.",
            QueueName);

        // Channel for receiving messages and acknowledgements.
        await using var consumerChannel =
            await _connection.CreateChannelAsync(
                cancellationToken: stoppingToken);

        await consumerChannel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: PrefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        // Separate channel for retry publishing.
        // Publisher confirms ensure that a retry copy has reached
        // RabbitMQ before the original message is acknowledged.
        var publisherOptions = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);

        await using var retryPublisherChannel =
            await _connection.CreateChannelAsync(
                publisherOptions,
                stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(
            consumerChannel);

        consumer.ReceivedAsync += (_, eventArgs) =>
            ProcessMessageAsync(
                consumerChannel,
                retryPublisherChannel,
                eventArgs,
                stoppingToken);

        await consumerChannel.BasicConsumeAsync(
            queue: QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "RabbitMQ consumer is listening on queue {QueueName}. " +
            "Prefetch: {PrefetchCount}. Max retries: {MaxRetryCount}.",
            QueueName,
            PrefetchCount,
            MaxRetryCount);

        try
        {
            await Task.Delay(
                Timeout.InfiniteTimeSpan,
                stoppingToken);
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation(
                "RabbitMQ consumer is stopping for queue {QueueName}.",
                QueueName);
        }
    }

    private async Task ProcessMessageAsync(
        IChannel consumerChannel,
        IChannel retryPublisherChannel,
        BasicDeliverEventArgs eventArgs,
        CancellationToken stoppingToken)
    {
        if (stoppingToken.IsCancellationRequested)
        {
            // Do not acknowledge. RabbitMQ will redeliver the message
            // after the channel is closed.
            return;
        }

        // Copy the body because RabbitMQ.Client 7 owns the
        // ReadOnlyMemory<byte> used by the delivery.
        var body = eventArgs.Body.ToArray();

        // Restore W3C trace context and create a Consumer Activity.
        using var consumerActivity =
            RabbitMqTraceContext.StartConsumerActivity(
                eventArgs.BasicProperties,
                QueueName);

        consumerActivity?.SetTag(
            "messaging.rabbitmq.destination.routing_key",
            eventArgs.RoutingKey);

        consumerActivity?.SetTag(
            "messaging.rabbitmq.delivery_tag",
            eventArgs.DeliveryTag);

        var eventType =
            eventArgs.BasicProperties.Type ?? string.Empty;

        try
        {
            var message = CatalogEventMessageReader.Read(
                body,
                eventArgs.BasicProperties);

            await using var scope =
                _scopeFactory.CreateAsyncScope();

            await HandleMessageAsync(
                message,
                eventType,
                scope.ServiceProvider,
                stoppingToken);
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogDebug(
                "Message processing was cancelled during shutdown. " +
                "Queue: {QueueName}, MessageId: {MessageId}.",
                QueueName,
                eventArgs.BasicProperties.MessageId);

            // Leave the message unacknowledged.
            return;
        }
        catch (Exception exception)
        {
            if (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            consumerActivity?.SetStatus(
                ActivityStatusCode.Error,
                exception.Message);

            consumerActivity?.SetTag(
                "error.type",
                exception.GetType().FullName);

            await HandleProcessingFailureAsync(
                consumerChannel,
                retryPublisherChannel,
                eventArgs,
                body,
                exception,
                stoppingToken);

            return;
        }

        // Acknowledge only after successful business processing.
        await consumerChannel.BasicAckAsync(
            deliveryTag: eventArgs.DeliveryTag,
            multiple: false,
            cancellationToken: stoppingToken);

        consumerActivity?.SetStatus(
            ActivityStatusCode.Ok);

        _logger.LogInformation(
            "Message processed and acknowledged. " +
            "Queue: {QueueName}, MessageId: {MessageId}.",
            QueueName,
            eventArgs.BasicProperties.MessageId);
    }

    private async Task HandleProcessingFailureAsync(
        IChannel consumerChannel,
        IChannel retryPublisherChannel,
        BasicDeliverEventArgs eventArgs,
        byte[] body,
        Exception exception,
        CancellationToken stoppingToken)
    {
        var messageId = eventArgs.BasicProperties.MessageId;

        // Permanent errors must not be retried.
        if (!IsTransient(exception))
        {
            _logger.LogError(
                exception,
                "Permanent error while processing message. " +
                "Queue: {QueueName}, MessageId: {MessageId}. " +
                "Sending message to DLQ.",
                QueueName,
                messageId);

            await SendToDeadLetterQueueAsync(
                consumerChannel,
                eventArgs,
                stoppingToken);

            return;
        }

        // Read the current retry counter from message headers.
        if (!TryGetRetryCount(
                eventArgs.BasicProperties.Headers,
                out var currentRetryCount))
        {
            _logger.LogError(
                "Invalid {RetryHeaderName} header. " +
                "Queue: {QueueName}, MessageId: {MessageId}. " +
                "Sending message to DLQ.",
                RetryHeaderName,
                QueueName,
                messageId);

            await SendToDeadLetterQueueAsync(
                consumerChannel,
                eventArgs,
                stoppingToken);

            return;
        }

        // The original delivery plus MaxRetryCount retries
        // have already been attempted.
        if (currentRetryCount >= MaxRetryCount)
        {
            _logger.LogError(
                exception,
                "Maximum retry count reached. " +
                "Queue: {QueueName}, MessageId: {MessageId}, " +
                "RetryCount: {RetryCount}. Sending message to DLQ.",
                QueueName,
                messageId,
                currentRetryCount);

            await SendToDeadLetterQueueAsync(
                consumerChannel,
                eventArgs,
                stoppingToken);

            return;
        }

        var nextRetryCount = currentRetryCount + 1;

        var retryDelay = GetRetryDelay(nextRetryCount);

        try
        {
            // Exponential backoff: 1, 2, 4 seconds.
            await Task.Delay(
                retryDelay,
                stoppingToken);

            // Serialize access to the retry publisher channel.
            await _retryPublisherSemaphore.WaitAsync(
                stoppingToken);

            try
            {
                var retryProperties = CreateRetryProperties(
                    eventArgs.BasicProperties,
                    nextRetryCount);

                // Publish directly to the original consumer queue.
                // The default exchange routes by exact queue name.
                await retryPublisherChannel.BasicPublishAsync(
                    exchange: string.Empty,
                    routingKey: QueueName,
                    mandatory: true,
                    basicProperties: retryProperties,
                    body: body,
                    cancellationToken: stoppingToken);
            }
            finally
            {
                _retryPublisherSemaphore.Release();
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogDebug(
                "Retry publication cancelled during shutdown. " +
                "Queue: {QueueName}, MessageId: {MessageId}.",
                QueueName,
                messageId);

            // Do not acknowledge the original message.
            return;
        }
        catch (Exception publishException)
        {
            _logger.LogError(
                publishException,
                "Failed to publish retry copy. " +
                "Original message remains unacknowledged. " +
                "Queue: {QueueName}, MessageId: {MessageId}.",
                QueueName,
                messageId);

            // If retry publishing fails, do not lose the original.
            await consumerChannel.BasicNackAsync(
                deliveryTag: eventArgs.DeliveryTag,
                multiple: false,
                requeue: true,
                cancellationToken: stoppingToken);

            return;
        }

        // The retry copy was confirmed by RabbitMQ.
        // Only now acknowledge the original delivery.
        await consumerChannel.BasicAckAsync(
            deliveryTag: eventArgs.DeliveryTag,
            multiple: false,
            cancellationToken: stoppingToken);

        _logger.LogWarning(
            exception,
            "Transient error. Retry copy published successfully. " +
            "Queue: {QueueName}, MessageId: {MessageId}, " +
            "Retry: {RetryCount}/{MaxRetryCount}, " +
            "Delay: {RetryDelay}.",
            QueueName,
            messageId,
            nextRetryCount,
            MaxRetryCount,
            retryDelay);
    }

    private async Task SendToDeadLetterQueueAsync(
        IChannel consumerChannel,
        BasicDeliverEventArgs eventArgs,
        CancellationToken stoppingToken)
    {
        // The main queue has x-dead-letter-exchange configured.
        // NACK with requeue=false causes RabbitMQ to route the
        // message through the DLX to this queue's DLQ.
        await consumerChannel.BasicNackAsync(
            deliveryTag: eventArgs.DeliveryTag,
            multiple: false,
            requeue: false,
            cancellationToken: stoppingToken);
    }

    private static TimeSpan GetRetryDelay(int retryNumber)
    {
        var seconds = Math.Pow(2, retryNumber - 1);

        return TimeSpan.FromSeconds(seconds);
    }

    private static BasicProperties CreateRetryProperties(
        IReadOnlyBasicProperties originalProperties,
        int retryCount)
    {
        // Copy all AMQP properties: MessageId, Type, CorrelationId,
        // ContentType, DeliveryMode, Timestamp, etc.
        var properties = new BasicProperties(
            originalProperties);

        // Clone headers so the original delivery metadata remains
        // unchanged while the retry counter is updated.
        var headers = originalProperties.Headers is null
            ? new Dictionary<string, object?>(
                StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, object?>(
                originalProperties.Headers,
                StringComparer.OrdinalIgnoreCase);

        // Keep traceparent, tracestate, x-correlation-id and
        // all other existing headers.
        headers[RetryHeaderName] = retryCount;

        properties.Headers = headers;

        return properties;
    }

    private static bool TryGetRetryCount(
        IDictionary<string, object?>? headers,
        out int retryCount)
    {
        retryCount = 0;

        if (headers is null)
        {
            return true;
        }

        object? headerValue = null;
        var headerFound = false;

        foreach (var header in headers)
        {
            if (string.Equals(
                    header.Key,
                    RetryHeaderName,
                    StringComparison.OrdinalIgnoreCase))
            {
                headerValue = header.Value;
                headerFound = true;
                break;
            }
        }

        // Initial messages have no retry header.
        if (!headerFound)
        {
            return true;
        }

        return TryConvertRetryCount(
            headerValue,
            out retryCount);
    }

    private static bool TryConvertRetryCount(
        object? value,
        out int retryCount)
    {
        retryCount = 0;

        switch (value)
        {
            case byte number:
                retryCount = number;
                break;

            case sbyte number when number >= 0:
                retryCount = number;
                break;

            case short number when number >= 0:
                retryCount = number;
                break;

            case ushort number:
                retryCount = number;
                break;

            case int number when number >= 0:
                retryCount = number;
                break;

            case uint number when number <= int.MaxValue:
                retryCount = (int)number;
                break;

            case long number
                when number >= 0 && number <= int.MaxValue:
                retryCount = (int)number;
                break;

            case string text:
                return int.TryParse(
                    text,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out retryCount)
                    && retryCount >= 0;

            case byte[] bytes:
                return int.TryParse(
                    Encoding.UTF8.GetString(bytes),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out retryCount)
                    && retryCount >= 0;

            case ReadOnlyMemory<byte> memory:
                return int.TryParse(
                    Encoding.UTF8.GetString(memory.Span),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out retryCount)
                    && retryCount >= 0;

            default:
                return false;
        }

        return retryCount >= 0;
    }
}
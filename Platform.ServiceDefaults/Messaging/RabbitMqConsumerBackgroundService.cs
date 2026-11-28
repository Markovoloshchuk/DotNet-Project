using System.Diagnostics;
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

    private readonly IConnection _connection;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger _logger;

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

        await using var channel =
            await _connection.CreateChannelAsync(
                cancellationToken: stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: PrefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += (_, eventArgs) =>
            ProcessMessageAsync(
                channel,
                eventArgs,
                stoppingToken);

        await channel.BasicConsumeAsync(
            queue: QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "RabbitMQ consumer is listening on queue {QueueName}. Prefetch: {PrefetchCount}.",
            QueueName,
            PrefetchCount);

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
        IChannel channel,
        BasicDeliverEventArgs eventArgs,
        CancellationToken stoppingToken)
    {
        if (stoppingToken.IsCancellationRequested)
        {
            // The message remains unacknowledged.
            // Closing the channel will make RabbitMQ redeliver it.
            return;
        }

        // Restore the parent trace context from RabbitMQ headers
        // and create a Consumer Activity for this delivery.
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
                eventArgs.Body,
                eventArgs.BasicProperties);

            // Each message gets its own scoped dependencies.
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

            // Do not acknowledge. RabbitMQ will redeliver it.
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

            var requeue = IsTransient(exception);

            if (requeue)
            {
                _logger.LogWarning(
                    exception,
                    "Temporary error while processing message. " +
                    "Queue: {QueueName}, MessageId: {MessageId}. " +
                    "Message will be requeued.",
                    QueueName,
                    eventArgs.BasicProperties.MessageId);
            }
            else
            {
                _logger.LogError(
                    exception,
                    "Permanent error while processing message. " +
                    "Queue: {QueueName}, MessageId: {MessageId}. " +
                    "Message will be sent to the DLQ.",
                    QueueName,
                    eventArgs.BasicProperties.MessageId);
            }

            await channel.BasicNackAsync(
                deliveryTag: eventArgs.DeliveryTag,
                multiple: false,
                requeue: requeue,
                cancellationToken: stoppingToken);

            return;
        }

        await channel.BasicAckAsync(
            deliveryTag: eventArgs.DeliveryTag,
            multiple: false,
            cancellationToken: stoppingToken);

        consumerActivity?.SetStatus(
            ActivityStatusCode.Ok);

        _logger.LogDebug(
            "Message processed and acknowledged. " +
            "Queue: {QueueName}, MessageId: {MessageId}.",
            QueueName,
            eventArgs.BasicProperties.MessageId);
    }
}
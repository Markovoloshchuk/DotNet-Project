using System.Diagnostics;
using System.Text;
using Catalog.Bll.IntegrationEvents;
using Catalog.Dal.Persistence;
using Microsoft.EntityFrameworkCore;
using Platform.ServiceDefaults.Messaging;
using RabbitMQ.Client;

namespace Catalog.Api.Messaging;

public sealed class OutboxPublisherBackgroundService : BackgroundService
{
    private const int BatchSize = 20;

    private static readonly TimeSpan PollingInterval =
        TimeSpan.FromSeconds(1);

    private readonly IConnection _connection;

    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ILogger<OutboxPublisherBackgroundService> _logger;

    public OutboxPublisherBackgroundService(
        IConnection connection,
        IServiceScopeFactory scopeFactory,
        ILogger<OutboxPublisherBackgroundService> logger)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(logger);

        _connection = connection;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Outbox publisher background service started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishPendingMessagesAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Unexpected error while processing the Outbox.");
            }

            try
            {
                await Task.Delay(
                    PollingInterval,
                    stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        _logger.LogInformation(
            "Outbox publisher background service stopped.");
    }

    private async Task PublishPendingMessagesAsync(
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<CatalogDbContext>();

        var now = DateTime.UtcNow;

        var pendingMessages = await dbContext.OutboxMessages
            .Where(message =>
                message.ProcessedAtUtc == null
                && (
                    message.NextAttemptAtUtc == null
                    || message.NextAttemptAtUtc <= now
                ))
            .OrderBy(message => message.OccurredAtUtc)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        if (pendingMessages.Count == 0)
        {
            return;
        }

        _logger.LogDebug(
            "Found {MessageCount} pending Outbox messages.",
            pendingMessages.Count);

        var channelOptions = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);

        await using var channel = await _connection.CreateChannelAsync(
            channelOptions,
            cancellationToken);

        foreach (var message in pendingMessages)
        {
            // Start a Producer Activity using the original
            // Catalog Activity context persisted in the Outbox.
            using var publishActivity =
                RabbitMqTraceContext.StartProducerActivity(
                    message.TraceParent,
                    RabbitMqTopology.ExchangeName);

            try
            {
                var routingKey = GetRoutingKey(
                    message.EventType);

                publishActivity?.SetTag(
                    "messaging.message.id",
                    message.EventId.ToString("D"));

                publishActivity?.SetTag(
                    "messaging.rabbitmq.destination.routing_key",
                    routingKey);

                // Inject the Producer Activity context into headers.
                // If sampling did not create an Activity, the helper
                // falls back to the parent TraceParent stored in Outbox.
                var headers =
                    RabbitMqTraceContext.CreateMessageHeaders(
                        message.TraceParent);

                headers["x-correlation-id"] =
                    Encoding.UTF8.GetBytes(
                        message.CorrelationId);

                var properties = new BasicProperties
                {
                    MessageId = message.EventId.ToString("D"),

                    Type = message.EventType,

                    ContentType = "application/json",

                    Persistent = true,

                    CorrelationId = message.CorrelationId,

                    Headers = headers
                };

                var body = Encoding.UTF8.GetBytes(
                    message.Payload);

                await channel.BasicPublishAsync(
                    exchange: RabbitMqTopology.ExchangeName,
                    routingKey: routingKey,
                    mandatory: true,
                    basicProperties: properties,
                    body: body,
                    cancellationToken: cancellationToken);

                // The broker confirmed the publication.
                publishActivity?.SetStatus(
                    ActivityStatusCode.Ok);

                message.MarkProcessed(DateTime.UtcNow);

                await dbContext.SaveChangesAsync(
                    cancellationToken);

                _logger.LogInformation(
                    "Outbox message published successfully. " +
                    "EventId: {EventId}, " +
                    "EventType: {EventType}, " +
                    "RoutingKey: {RoutingKey}, " +
                    "TraceParent: {TraceParent}",
                    message.EventId,
                    message.EventType,
                    routingKey,
                    message.TraceParent);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                publishActivity?.SetStatus(
                    ActivityStatusCode.Error,
                    exception.Message);

                publishActivity?.SetTag(
                    "error.type",
                    exception.GetType().FullName);

                message.RegisterFailure(
                    exception.ToString(),
                    DateTime.UtcNow);

                try
                {
                    await dbContext.SaveChangesAsync(
                        cancellationToken);
                }
                catch (Exception persistenceException)
                {
                    _logger.LogError(
                        persistenceException,
                        "Failed to persist Outbox failure state for {EventId}.",
                        message.EventId);
                }

                _logger.LogWarning(
                    exception,
                    "Failed to publish Outbox message {EventId}. " +
                    "Attempt: {AttemptCount}. " +
                    "Next attempt: {NextAttemptAtUtc}",
                    message.EventId,
                    message.AttemptCount,
                    message.NextAttemptAtUtc);

                if (!channel.IsOpen)
                {
                    break;
                }
            }
        }
    }

    private static string GetRoutingKey(string eventType)
    {
        return eventType switch
        {
            nameof(ProductPriceChangedIntegrationEvent) =>
                RabbitMqTopology.ProductPriceChangedRoutingKey,

            nameof(ProductRenamedIntegrationEvent) =>
                RabbitMqTopology.ProductRenamedRoutingKey,

            _ => throw new InvalidOperationException(
                $"Unsupported integration event type: {eventType}.")
        };
    }
}
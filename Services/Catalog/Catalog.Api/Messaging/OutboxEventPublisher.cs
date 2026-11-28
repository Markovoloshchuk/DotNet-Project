using System.Text.Json;
using Catalog.Bll.IntegrationEvents;
using Catalog.Bll.Interfaces;
using Catalog.Dal.Persistence;
using Platform.ServiceDefaults.Messaging;

namespace Catalog.Api.Messaging;

public sealed class OutboxEventPublisher : IEventPublisher
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

    private readonly CatalogDbContext _dbContext;

    private readonly ILogger<OutboxEventPublisher> _logger;

    public OutboxEventPublisher(
        CatalogDbContext dbContext,
        ILogger<OutboxEventPublisher> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _logger = logger;
    }

    public Task PublishAsync(
        IIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        cancellationToken.ThrowIfCancellationRequested();

        var payload = JsonSerializer.Serialize(
            integrationEvent,
            integrationEvent.GetType(),
            JsonOptions);

        // Capture the original HTTP/Catalog Activity context
        // before the Outbox worker publishes the event later.
        var traceParent =
            RabbitMqTraceContext.CaptureCurrentTraceParent();

        var outboxMessage = new OutboxMessage(
            eventId: integrationEvent.EventId,
            eventType: integrationEvent.GetType().Name,
            correlationId: integrationEvent.CorrelationId,
            payload: payload,
            occurredAtUtc: integrationEvent.OccurredAt.UtcDateTime,
            traceParent: traceParent);

        _dbContext.OutboxMessages.Add(outboxMessage);

        _logger.LogInformation(
            "Integration event {EventType} added to Outbox. " +
            "EventId: {EventId}, " +
            "CorrelationId: {CorrelationId}, " +
            "TraceParent captured: {TraceParentCaptured}",
            integrationEvent.GetType().Name,
            integrationEvent.EventId,
            integrationEvent.CorrelationId,
            !string.IsNullOrWhiteSpace(traceParent));

        // Do NOT call SaveChangesAsync here.
        // The business operation must save the entity and
        // the outbox message together.
        return Task.CompletedTask;
    }
}
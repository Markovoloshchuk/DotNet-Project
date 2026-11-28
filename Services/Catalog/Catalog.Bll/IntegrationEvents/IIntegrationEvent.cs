namespace Catalog.Bll.IntegrationEvents;

/// <summary>
/// Represents an immutable event published by the Catalog service.
/// </summary>
public interface IIntegrationEvent
{
    Guid EventId { get; }

    DateTimeOffset OccurredAt { get; }

    string CorrelationId { get; }
}
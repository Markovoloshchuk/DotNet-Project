namespace Catalog.Bll.IntegrationEvents;

/// <summary>
/// Published when a catalog product is renamed.
///
/// ProductId maps to MedicalService.ServiceId.
/// ProductName maps to MedicalService.ServiceName.
/// Price contains the current price to make the event self-contained.
/// </summary>
public sealed record ProductRenamedIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    long ProductId,
    string ProductName,
    decimal Price) : IIntegrationEvent;
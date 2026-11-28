namespace Catalog.Bll.IntegrationEvents;

/// <summary>
/// Published when the price of a catalog product changes.
///
/// ProductId maps to MedicalService.ServiceId.
/// ProductName maps to MedicalService.ServiceName.
/// </summary>
public sealed record ProductPriceChangedIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    long ProductId,
    string ProductName,
    decimal Price) : IIntegrationEvent;
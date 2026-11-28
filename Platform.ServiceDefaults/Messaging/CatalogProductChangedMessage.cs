namespace Platform.ServiceDefaults.Messaging;

/// <summary>
/// Common message contract for Catalog integration events.
/// Both ProductPriceChangedIntegrationEvent and
/// ProductRenamedIntegrationEvent have the same payload shape.
/// </summary>
public sealed record CatalogProductChangedMessage(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    long ProductId,
    string ProductName,
    decimal Price);
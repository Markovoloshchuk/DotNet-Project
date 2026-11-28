namespace Platform.ServiceDefaults.Messaging;

public static class CatalogEventTypes
{
    public const string ProductPriceChanged =
        "ProductPriceChangedIntegrationEvent";

    public const string ProductRenamed =
        "ProductRenamedIntegrationEvent";

    public static bool IsSupported(string? eventType)
    {
        return eventType is
            ProductPriceChanged or
            ProductRenamed;
    }
}
namespace Platform.ServiceDefaults.Messaging;

public static class RabbitMqTopology
{
    // Main exchange.
    public const string ExchangeName = "catalog-events";

    // Dead Letter Exchange.
    public const string DeadLetterExchangeName =
        "catalog-events.dlx";

    // Event routing keys.
    public const string ProductPriceChangedRoutingKey =
        "product.price_changed";

    public const string ProductRenamedRoutingKey =
        "product.renamed";

    // Binding pattern for product events.
    public const string ProductEventsBindingPattern =
        "product.*";

    // Orders consumer queue.
    public const string OrdersQueueName =
        "orders.catalog-sync";

    // Reviews consumer queue.
    public const string ReviewsQueueName =
        "reviews.catalog-sync";

    // Orders Dead Letter Queue.
    public const string OrdersDeadLetterQueueName =
        "orders.catalog-sync.dlq";

    // Reviews Dead Letter Queue.
    public const string ReviewsDeadLetterQueueName =
        "reviews.catalog-sync.dlq";

    // Dead letter routing keys.
    public const string OrdersDeadLetterRoutingKey =
        "orders.catalog-sync.dlq";

    public const string ReviewsDeadLetterRoutingKey =
        "reviews.catalog-sync.dlq";
}
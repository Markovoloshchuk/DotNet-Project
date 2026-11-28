using Feedback.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using Platform.ServiceDefaults.Messaging;

namespace Feedback.WebApi.Messaging;

public sealed class ProductReviewCatalogEventHandler
{
    private readonly MongoDbContext _context;

    private readonly ILogger<ProductReviewCatalogEventHandler> _logger;

    public ProductReviewCatalogEventHandler(
        MongoDbContext context,
        ILogger<ProductReviewCatalogEventHandler> logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(logger);

        _context = context;
        _logger = logger;
    }

    public async Task HandleAsync(
        CatalogProductChangedMessage message,
        string eventType,
        CancellationToken ct = default)
    {
        var eventId = message.EventId.ToString("D");

        // Fast idempotency check.
        var alreadyProcessed = await _context.ProcessedEvents
            .Find(item => item.EventId == eventId)
            .AnyAsync(ct);

        if (alreadyProcessed)
        {
            _logger.LogInformation(
                "Duplicate Catalog event ignored by Feedback. " +
                "EventId: {EventId}.",
                eventId);

            return;
        }

        var occurredAtUtc = DateTime.SpecifyKind(
            message.OccurredAt.UtcDateTime,
            DateTimeKind.Utc);

        // MongoDB Date stores milliseconds. Ticks preserve the
        // higher precision of DateTimeOffset for ordering events.
        var occurredAtTicks = occurredAtUtc.Ticks;

        // Update all reviews of this product, but only if the
        // incoming event is not older than the last applied event.
        var filter = new BsonDocument
        {
            {
                "productId",
                new BsonInt64(message.ProductId)
            },
            {
                "$or",
                new BsonArray
                {
                    new BsonDocument(
                        "lastCatalogEventAtTicks",
                        new BsonDocument("$exists", false)),

                    new BsonDocument(
                        "lastCatalogEventAtTicks",
                        new BsonDocument(
                            "$lte",
                            new BsonInt64(occurredAtTicks)))
                }
            }
        };

        var update = new BsonDocument
        {
            {
                "$set",
                new BsonDocument
                {
                    { "productName", message.ProductName },
                    {
                        "lastCatalogEventAtTicks",
                        new BsonInt64(occurredAtTicks)
                    },
                    {
                        "lastCatalogEventAtUtc",
                        new BsonDateTime(occurredAtUtc)
                    }
                }
            },
            {
                "$currentDate",
                new BsonDocument("updatedAtUtc", true)
            }
        };

        var updateResult = await _context.ProductReviews
            .UpdateManyAsync(
                filter,
                update,
                cancellationToken: ct);

        _logger.LogInformation(
            "Feedback updated product reviews from Catalog event. " +
            "EventId: {EventId}, ProductId: {ProductId}, " +
            "ProductName: {ProductName}, Matched: {MatchedCount}, " +
            "Modified: {ModifiedCount}.",
            eventId,
            message.ProductId,
            message.ProductName,
            updateResult.MatchedCount,
            updateResult.ModifiedCount);

        if (updateResult.MatchedCount == 0)
        {
            _logger.LogWarning(
                "No ProductReviews were found for ProductId {ProductId}. " +
                "The event will still be marked as processed.",
                message.ProductId);
        }

        // Store the idempotency marker only after UpdateMany succeeds.
        // If the process crashes before this insert, replaying the
        // event is safe: the update is deterministic and timestamp-guarded.
        var processedEvent = new ProcessedCatalogEventDocument
        {
            EventId = eventId,
            EventType = eventType,
            ProcessedAtUtc = DateTime.UtcNow
        };

        try
        {
            await _context.ProcessedEvents.InsertOneAsync(
                processedEvent,
                cancellationToken: ct);
        }
        catch (MongoWriteException exception)
            when (exception.WriteError?.Code == 11000)
        {
            // Another delivery may have inserted the same EventId.
            // The product update is idempotent, so this is safe.
            _logger.LogInformation(
                "Catalog event was concurrently marked as processed. " +
                "EventId: {EventId}.",
                eventId);
        }
    }
}
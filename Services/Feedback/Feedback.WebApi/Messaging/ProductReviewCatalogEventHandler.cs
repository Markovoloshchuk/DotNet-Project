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
        var correlationId = message.CorrelationId;
        var productId = message.ProductId;

        var occurredAtUtc = DateTime.SpecifyKind(
            message.OccurredAt.UtcDateTime,
            DateTimeKind.Utc);

        var occurredAtTicks = occurredAtUtc.Ticks;

        // Update all reviews of this product, but do not overwrite
        // data that was already updated by a newer Catalog event.
        var filter = new BsonDocument
        {
            {
                "productId",
                new BsonInt64(productId)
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

        var processedEvent = new ProcessedCatalogEventDocument
        {
            EventId = eventId,
            EventType = eventType,
            ProcessedAtUtc = DateTime.UtcNow
        };

        using var session = await _context.Client.StartSessionAsync(
            cancellationToken: ct);

        session.StartTransaction();

        try
        {
            // Idempotency check inside the transaction.
            var alreadyProcessed = await _context.ProcessedEvents
                .Find(
                    session,
                    item => item.EventId == eventId)
                .AnyAsync(ct);

            if (alreadyProcessed)
            {
                await session.CommitTransactionAsync(ct);

                _logger.LogInformation(
                    "Duplicate Catalog event ignored by Feedback. " +
                    "EventId: {EventId}, EventType: {EventType}, " +
                    "ProductId: {ProductId}, " +
                    "CorrelationId: {CorrelationId}.",
                    eventId,
                    eventType,
                    productId,
                    correlationId);

                return;
            }

            // Business update inside the transaction.
            var updateResult = await _context.ProductReviews
                .UpdateManyAsync(
                    session,
                    filter,
                    update,
                    cancellationToken: ct);

            // Idempotency marker inside the SAME transaction.
            await _context.ProcessedEvents.InsertOneAsync(
                session,
                processedEvent,
                cancellationToken: ct);

            // Both operations become visible together.
            await session.CommitTransactionAsync(ct);

            if (updateResult.MatchedCount == 0)
            {
                _logger.LogWarning(
                    "No ProductReviews were found for Catalog event. " +
                    "EventId: {EventId}, EventType: {EventType}, " +
                    "ProductId: {ProductId}, " +
                    "CorrelationId: {CorrelationId}.",
                    eventId,
                    eventType,
                    productId,
                    correlationId);
            }

            _logger.LogInformation(
                "Catalog event processed successfully by Feedback. " +
                "EventId: {EventId}, EventType: {EventType}, " +
                "ProductId: {ProductId}, ProductName: {ProductName}, " +
                "CorrelationId: {CorrelationId}, " +
                "Matched: {MatchedCount}, Modified: {ModifiedCount}.",
                eventId,
                eventType,
                productId,
                message.ProductName,
                correlationId,
                updateResult.MatchedCount,
                updateResult.ModifiedCount);
        }
        catch (MongoWriteException exception)
            when (exception.WriteError?.Code == 11000)
        {
            await AbortTransactionSafelyAsync(session);

            // A concurrent transaction may have inserted
            // the same EventId. The unique _id prevents duplication.
            _logger.LogInformation(
                exception,
                "Duplicate Catalog event detected during Feedback processing. " +
                "EventId: {EventId}, EventType: {EventType}, " +
                "ProductId: {ProductId}, " +
                "CorrelationId: {CorrelationId}.",
                eventId,
                eventType,
                productId,
                correlationId);
        }
        catch (Exception exception)
        {
            await AbortTransactionSafelyAsync(session);

            _logger.LogError(
                exception,
                "Failed to process Catalog event in Feedback. " +
                "EventId: {EventId}, EventType: {EventType}, " +
                "ProductId: {ProductId}, " +
                "CorrelationId: {CorrelationId}.",
                eventId,
                eventType,
                productId,
                correlationId);

            throw;
        }
    }

    private async Task AbortTransactionSafelyAsync(
        IClientSessionHandle session)
    {
        if (!session.IsInTransaction)
        {
            return;
        }

        try
        {
            await session.AbortTransactionAsync(
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Failed to abort Feedback MongoDB transaction.");
        }
    }
}
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Feedback.Infrastructure.Persistence;

public sealed class ProcessedCatalogEventDocument
{
    // MongoDB automatically creates a unique index for _id.
    [BsonId]
    public string EventId { get; set; } = string.Empty;

    [BsonElement("eventType")]
    public string EventType { get; set; } = string.Empty;

    [BsonElement("processedAtUtc")]
    [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
    public DateTime ProcessedAtUtc { get; set; }
}
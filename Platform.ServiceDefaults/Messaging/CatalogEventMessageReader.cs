using System.Text.Json;
using RabbitMQ.Client;

namespace Platform.ServiceDefaults.Messaging;

public static class CatalogEventMessageReader
{
    private const int MaximumProductNameLength = 150;
    private const int MaximumCorrelationIdLength = 128;

    private const decimal MaximumPrice = 99_999_999.99m;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };

    public static CatalogProductChangedMessage Read(
        ReadOnlyMemory<byte> body,
        IReadOnlyBasicProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);

        var eventType = properties.Type;

        if (!CatalogEventTypes.IsSupported(eventType))
        {
            throw new InvalidDataException(
                $"Unsupported Catalog event type: '{eventType}'.");
        }

        var message =
            JsonSerializer.Deserialize<CatalogProductChangedMessage>(
                body.Span,
                JsonOptions);

        if (message is null)
        {
            throw new JsonException(
                "The Catalog event payload is empty.");
        }

        Validate(message, properties.MessageId);

        return message;
    }

    private static void Validate(
        CatalogProductChangedMessage message,
        string? messageId)
    {
        if (message.EventId == Guid.Empty)
        {
            throw new InvalidDataException(
                "EventId cannot be empty.");
        }

        if (!Guid.TryParse(messageId, out var parsedMessageId)
            || parsedMessageId != message.EventId)
        {
            throw new InvalidDataException(
                "MessageId must match the EventId in the payload.");
        }

        if (message.OccurredAt == default)
        {
            throw new InvalidDataException(
                "OccurredAt is required.");
        }

        if (message.ProductId <= 0)
        {
            throw new InvalidDataException(
                "ProductId must be positive.");
        }

        if (string.IsNullOrWhiteSpace(message.ProductName)
            || message.ProductName.Length > MaximumProductNameLength)
        {
            throw new InvalidDataException(
                $"ProductName must contain between 1 and {MaximumProductNameLength} characters.");
        }

        if (message.Price < 0 || message.Price > MaximumPrice)
        {
            throw new InvalidDataException(
                $"Price must be between 0 and {MaximumPrice}.");
        }

        if (string.IsNullOrWhiteSpace(message.CorrelationId)
            || message.CorrelationId.Length > MaximumCorrelationIdLength)
        {
            throw new InvalidDataException(
                $"CorrelationId must contain between 1 and {MaximumCorrelationIdLength} characters.");
        }
    }
}
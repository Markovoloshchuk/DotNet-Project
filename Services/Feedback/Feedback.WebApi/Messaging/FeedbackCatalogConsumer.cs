using System.Net.Sockets;
using Feedback.WebApi.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using Platform.ServiceDefaults.Messaging;
using RabbitMQ.Client;

namespace Feedback.WebApi.Messaging;

public sealed class FeedbackCatalogConsumer
    : RabbitMqConsumerBackgroundService
{
    public FeedbackCatalogConsumer(
        IConnection connection,
        IServiceScopeFactory scopeFactory,
        ILogger<FeedbackCatalogConsumer> logger)
        : base(connection, scopeFactory, logger)
    {
    }

    protected override string QueueName =>
        RabbitMqTopology.ReviewsQueueName;

    protected override async Task HandleMessageAsync(
        CatalogProductChangedMessage message,
        string eventType,
        IServiceProvider scopedServices,
        CancellationToken cancellationToken)
    {
        var handler = scopedServices
            .GetRequiredService<ProductReviewCatalogEventHandler>();

        await handler.HandleAsync(
            message,
            eventType,
            cancellationToken);
    }

    protected override bool IsTransient(Exception exception)
    {
        for (
            Exception? current = exception;
            current is not null;
            current = current.InnerException)
        {
            if (current is
                MongoConnectionException or
                MongoExecutionTimeoutException or
                TimeoutException or
                SocketException)
            {
                return true;
            }
        }

        return false;
    }
}
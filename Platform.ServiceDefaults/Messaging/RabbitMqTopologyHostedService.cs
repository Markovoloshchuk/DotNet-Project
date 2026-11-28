using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Platform.ServiceDefaults.Messaging;

public sealed class RabbitMqTopologyHostedService : IHostedService
{
    private readonly IConnection _connection;

    private readonly ILogger<RabbitMqTopologyHostedService> _logger;

    public RabbitMqTopologyHostedService(
        IConnection connection,
        ILogger<RabbitMqTopologyHostedService> logger)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(logger);

        _connection = connection;
        _logger = logger;
    }

    public async Task StartAsync(
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Starting RabbitMQ topology initialization.");

        // A separate channel is used for topology declaration.
        await using var channel =
            await _connection.CreateChannelAsync(
                cancellationToken: cancellationToken);

        // Declare the main Topic Exchange.
        await channel.ExchangeDeclareAsync(
            exchange: RabbitMqTopology.ExchangeName,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        // Declare the Dead Letter Exchange.
        await channel.ExchangeDeclareAsync(
            exchange: RabbitMqTopology.DeadLetterExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        // Configure Orders queue and its DLQ.
        await DeclareConsumerQueueAsync(
            channel,
            RabbitMqTopology.OrdersQueueName,
            RabbitMqTopology.OrdersDeadLetterQueueName,
            RabbitMqTopology.OrdersDeadLetterRoutingKey,
            cancellationToken);

        // Configure Reviews queue and its DLQ.
        await DeclareConsumerQueueAsync(
            channel,
            RabbitMqTopology.ReviewsQueueName,
            RabbitMqTopology.ReviewsDeadLetterQueueName,
            RabbitMqTopology.ReviewsDeadLetterRoutingKey,
            cancellationToken);

        _logger.LogInformation(
            "RabbitMQ topology initialization completed successfully. " +
            "Exchange: {ExchangeName}, " +
            "DeadLetterExchange: {DeadLetterExchangeName}",
            RabbitMqTopology.ExchangeName,
            RabbitMqTopology.DeadLetterExchangeName);
    }

    private static async Task DeclareConsumerQueueAsync(
        IChannel channel,
        string queueName,
        string deadLetterQueueName,
        string deadLetterRoutingKey,
        CancellationToken cancellationToken)
    {
        // Main queue configuration.
        // Failed messages are automatically redirected to the DLX.
        var queueArguments = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] =
                RabbitMqTopology.DeadLetterExchangeName,

            ["x-dead-letter-routing-key"] =
                deadLetterRoutingKey
        };

        // Declare the main durable queue.
        await channel.QueueDeclareAsync(
            queue: queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: queueArguments,
            cancellationToken: cancellationToken);

        // Bind the queue to all product events.
        await channel.QueueBindAsync(
            queue: queueName,
            exchange: RabbitMqTopology.ExchangeName,
            routingKey: RabbitMqTopology.ProductEventsBindingPattern,
            cancellationToken: cancellationToken);

        // Declare the durable Dead Letter Queue.
        await channel.QueueDeclareAsync(
            queue: deadLetterQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);

        // Bind the DLQ to the Dead Letter Exchange.
        await channel.QueueBindAsync(
            queue: deadLetterQueueName,
            exchange: RabbitMqTopology.DeadLetterExchangeName,
            routingKey: deadLetterRoutingKey,
            cancellationToken: cancellationToken);
    }

    public Task StopAsync(
        CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
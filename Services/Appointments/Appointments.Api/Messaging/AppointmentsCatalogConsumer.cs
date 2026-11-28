using Appointments.Dal.UnitOfWork;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Platform.ServiceDefaults.Messaging;
using RabbitMQ.Client;

namespace Appointments.Api.Messaging;

public sealed class AppointmentsCatalogConsumer
    : RabbitMqConsumerBackgroundService
{
    public AppointmentsCatalogConsumer(
        IConnection connection,
        IServiceScopeFactory scopeFactory,
        ILogger<AppointmentsCatalogConsumer> logger)
        : base(connection, scopeFactory, logger)
    {
    }

    protected override string QueueName =>
        RabbitMqTopology.OrdersQueueName;

    protected override async Task HandleMessageAsync(
        CatalogProductChangedMessage message,
        string eventType,
        IServiceProvider scopedServices,
        CancellationToken cancellationToken)
    {
        var handler = scopedServices
            .GetRequiredService<AppointmentsCatalogEventHandler>();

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
            if (current is TimeoutException)
            {
                return true;
            }

            if (current is SqlException sqlException
                && sqlException.Number is
                    -2 or
                    2 or
                    53 or
                    64 or
                    233 or
                    1205 or
                    10053 or
                    10054 or
                    10060 or
                    40197 or
                    40501 or
                    40613 or
                    49918 or
                    49919 or
                    49920)
            {
                return true;
            }
        }

        return false;
    }
}
using System.Data;
using Appointments.Dal.UnitOfWork;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Platform.ServiceDefaults.Messaging;

namespace Appointments.Api.Messaging;

public sealed class AppointmentsCatalogEventHandler
{
    private readonly IUnitOfWork _unitOfWork;

    private readonly ILogger<AppointmentsCatalogEventHandler> _logger;

    public AppointmentsCatalogEventHandler(
        IUnitOfWork unitOfWork,
        ILogger<AppointmentsCatalogEventHandler> logger)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(logger);

        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task HandleAsync(
        CatalogProductChangedMessage message,
        string eventType,
        CancellationToken ct = default)
    {
        var eventId = message.EventId;
        var correlationId = message.CorrelationId;
        var productId = message.ProductId;

        await _unitOfWork.BeginTransactionAsync(
            IsolationLevel.Serializable,
            ct);

        try
        {
            // Idempotency check inside the SQL transaction.
            var alreadyProcessed =
                await _unitOfWork.ProcessedEvents.ExistsAsync(
                    eventId,
                    ct);

            if (alreadyProcessed)
            {
                await _unitOfWork.CommitAsync(ct);

                _logger.LogInformation(
                    "Duplicate Catalog event ignored by Appointments. " +
                    "EventId: {EventId}, EventType: {EventType}, " +
                    "ProductId: {ProductId}, " +
                    "CorrelationId: {CorrelationId}.",
                    eventId,
                    eventType,
                    productId,
                    correlationId);

                return;
            }

            // Update the local Products replica.
            await _unitOfWork.Products.UpsertFromCatalogAsync(
                productId: productId,
                productName: message.ProductName,
                price: message.Price,
                occurredAtUtc: message.OccurredAt.UtcDateTime,
                ct: ct);

            // Save the idempotency marker in the same transaction.
            await _unitOfWork.ProcessedEvents.AddAsync(
                eventId,
                eventType,
                ct);

            await _unitOfWork.CommitAsync(ct);

            _logger.LogInformation(
                "Catalog event processed successfully by Appointments. " +
                "EventId: {EventId}, EventType: {EventType}, " +
                "ProductId: {ProductId}, ProductName: {ProductName}, " +
                "Price: {Price}, CorrelationId: {CorrelationId}.",
                eventId,
                eventType,
                productId,
                message.ProductName,
                message.Price,
                correlationId);
        }
        catch (SqlException exception)
            when (exception.Number is 2601 or 2627)
        {
            await _unitOfWork.RollbackAsync(
                CancellationToken.None);

            _logger.LogInformation(
                exception,
                "Duplicate Catalog event detected by SQL Server. " +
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
            await _unitOfWork.RollbackAsync(
                CancellationToken.None);

            _logger.LogError(
                exception,
                "Failed to process Catalog event in Appointments. " +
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
}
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
        await _unitOfWork.BeginTransactionAsync(
            IsolationLevel.Serializable,
            ct);

        try
        {
            // Idempotency check and business update run
            // inside the same SQL transaction.
            var alreadyProcessed =
                await _unitOfWork.ProcessedEvents.ExistsAsync(
                    message.EventId,
                    ct);

            if (alreadyProcessed)
            {
                await _unitOfWork.CommitAsync(ct);

                _logger.LogInformation(
                    "Duplicate Catalog event ignored. EventId: {EventId}.",
                    message.EventId);

                return;
            }

            // Update the local Products replica.
            await _unitOfWork.Products.UpsertFromCatalogAsync(
                productId: message.ProductId,
                productName: message.ProductName,
                price: message.Price,
                occurredAtUtc: message.OccurredAt.UtcDateTime,
                ct: ct);

            // Save the idempotency marker in the same transaction.
            await _unitOfWork.ProcessedEvents.AddAsync(
                message.EventId,
                eventType,
                ct);

            await _unitOfWork.CommitAsync(ct);

            _logger.LogInformation(
                "Catalog event processed by Appointments. " +
                "EventId: {EventId}, ProductId: {ProductId}, " +
                "ProductName: {ProductName}, Price: {Price}.",
                message.EventId,
                message.ProductId,
                message.ProductName,
                message.Price);
        }
        catch (SqlException exception)
            when (exception.Number is 2601 or 2627)
        {
            // A concurrent delivery may have inserted the same EventId.
            // Roll back and treat the duplicate as already processed.
            await _unitOfWork.RollbackAsync(
                CancellationToken.None);

            _logger.LogInformation(
                exception,
                "Duplicate Catalog event was detected by the database. " +
                "EventId: {EventId}.",
                message.EventId);
        }
        catch (Exception exception)
        {
            await _unitOfWork.RollbackAsync(
                CancellationToken.None);

            _logger.LogError(
                exception,
                "Failed to process Catalog event in Appointments. " +
                "EventId: {EventId}, ProductId: {ProductId}.",
                message.EventId,
                message.ProductId);

            throw;
        }
    }
}
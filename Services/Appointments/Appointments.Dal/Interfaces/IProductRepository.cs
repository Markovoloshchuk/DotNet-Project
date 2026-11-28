namespace Appointments.Dal.Interfaces;

public interface IProductRepository
{
    Task UpsertFromCatalogAsync(
        long productId,
        string productName,
        decimal price,
        DateTime occurredAtUtc,
        CancellationToken ct = default);
}
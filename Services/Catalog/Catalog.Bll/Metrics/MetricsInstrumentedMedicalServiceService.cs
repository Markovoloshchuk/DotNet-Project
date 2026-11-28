using Catalog.Bll.DTOs.Common;
using Catalog.Bll.DTOs.MedicalServices;
using Catalog.Bll.Interfaces;

namespace Catalog.Bll.Metrics;

public sealed class MetricsInstrumentedMedicalServiceService(
    IMedicalServiceService inner,
    CatalogMetrics metrics)
    : IMedicalServiceService
{
    public Task<IReadOnlyList<MedicalServiceDto>> GetAllAsync(
        CancellationToken ct = default)
    {
        return metrics.MeasureAsync(
            "get_all",
            () => inner.GetAllAsync(ct));
    }

    public Task<MedicalServiceDto> GetByIdAsync(
        long id,
        CancellationToken ct = default)
    {
        return metrics.MeasureAsync(
            "get_by_id",
            () => inner.GetByIdAsync(id, ct));
    }

    public Task<PagedResultDto<MedicalServiceDto>> SearchAsync(
        SearchMedicalServicesDto filter,
        CancellationToken ct = default)
    {
        return metrics.MeasureAsync(
            "search",
            () => inner.SearchAsync(filter, ct));
    }

    public Task<IReadOnlyList<MedicalServiceDto>> GetTopByPriceAsync(
        int count,
        CancellationToken ct = default)
    {
        return metrics.MeasureAsync(
            "get_top_by_price",
            () => inner.GetTopByPriceAsync(count, ct));
    }

    public async Task<MedicalServiceDto> CreateAsync(
        CreateMedicalServiceDto dto,
        CancellationToken ct = default)
    {
        var created = await metrics.MeasureAsync(
            "create",
            () => inner.CreateAsync(dto, ct));

        metrics.RecordCreated(created.IsActive);

        if (created.IsActive)
        {
            metrics.ChangeActiveMedicalServices(1);
        }

        return created;
    }

    public async Task<MedicalServiceDto> UpdateAsync(
        long id,
        UpdateMedicalServiceDto dto,
        CancellationToken ct = default)
    {
        var result = await metrics.MeasureAsync(
            "update",
            async () =>
            {
                var existing = await inner.GetByIdAsync(id, ct);

                var updated = await inner.UpdateAsync(id, dto, ct);

                return (Existing: existing, Updated: updated);
            });

        metrics.RecordUpdated(result.Updated.IsActive);

        if (result.Existing.IsActive != result.Updated.IsActive)
        {
            var delta = result.Updated.IsActive ? 1 : -1;

            metrics.ChangeActiveMedicalServices(delta);
        }

        return result.Updated;
    }

    public async Task DeleteAsync(
        long id,
        CancellationToken ct = default)
    {
        var deleted = await metrics.MeasureAsync(
            "delete",
            async () =>
            {
                var existing = await inner.GetByIdAsync(id, ct);

                await inner.DeleteAsync(id, ct);

                return existing;
            });

        metrics.RecordDeleted(deleted.IsActive);

        if (deleted.IsActive)
        {
            metrics.ChangeActiveMedicalServices(-1);
        }
    }
}
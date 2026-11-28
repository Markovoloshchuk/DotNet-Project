using Appointments.Bll.DTOs.Appointments;
using Appointments.Bll.Interfaces;
using Appointments.Domain.Constants;

namespace Appointments.Bll.Metrics;

public sealed class MetricsInstrumentedAppointmentService(
    IAppointmentService inner,
    AppointmentMetrics metrics)
    : IAppointmentService
{
    public Task<AppointmentDto> GetByIdAsync(
        long id,
        CancellationToken ct = default)
    {
        return metrics.MeasureAsync(
            "get_by_id",
            () => inner.GetByIdAsync(id, ct));
    }

    public Task<IReadOnlyList<AppointmentDto>> GetAllAsync(
        CancellationToken ct = default)
    {
        return metrics.MeasureAsync(
            "get_all",
            () => inner.GetAllAsync(ct));
    }

    public async Task<AppointmentDto> CreateAsync(
        CreateAppointmentDto dto,
        CancellationToken ct = default)
    {
        var created = await metrics.MeasureAsync(
            "create",
            () => inner.CreateAsync(dto, ct));

        metrics.RecordCreated(created.Status);

        if (IsScheduled(created.Status))
        {
            metrics.ChangeScheduledAppointments(1);
        }

        return created;
    }

    public async Task<AppointmentDto> UpdateAsync(
        long id,
        UpdateAppointmentDto dto,
        CancellationToken ct = default)
    {
        var updated = await metrics.MeasureAsync(
            "update",
            () => inner.UpdateAsync(id, dto, ct));

        metrics.RecordUpdated(updated.Status);

        return updated;
    }

    public async Task DeleteAsync(
        long id,
        CancellationToken ct = default)
    {
        var deletedAppointment = await metrics.MeasureAsync(
            "delete",
            async () =>
            {
                var current = await inner.GetByIdAsync(id, ct);

                await inner.DeleteAsync(id, ct);

                return current;
            });

        metrics.RecordDeleted(deletedAppointment.Status);

        if (IsScheduled(deletedAppointment.Status))
        {
            metrics.ChangeScheduledAppointments(-1);
        }
    }

    private static bool IsScheduled(string status)
    {
        return string.Equals(
            status,
            AppointmentStatuses.Scheduled,
            StringComparison.OrdinalIgnoreCase);
    }
}
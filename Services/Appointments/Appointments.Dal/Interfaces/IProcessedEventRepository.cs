namespace Appointments.Dal.Interfaces;

public interface IProcessedEventRepository
{
    Task<bool> ExistsAsync(
        Guid eventId,
        CancellationToken ct = default);

    Task AddAsync(
        Guid eventId,
        string eventType,
        CancellationToken ct = default);
}
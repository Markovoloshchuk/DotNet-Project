using System.Diagnostics;
using System.Diagnostics.Metrics;
using Appointments.Domain.Constants;

namespace Appointments.Bll.Metrics;

public sealed class AppointmentMetrics
{
    private const string MeterName = "Appointments.Api";

    private readonly Counter<long> _createdCounter;
    private readonly Counter<long> _updatedCounter;
    private readonly Counter<long> _deletedCounter;
    private readonly Histogram<double> _operationDuration;

    private long _scheduledAppointments;

    public AppointmentMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(MeterName);

        _createdCounter = meter.CreateCounter<long>(
            "appointments.created",
            unit: "appointments",
            description: "Number of successfully created appointments.");

        _updatedCounter = meter.CreateCounter<long>(
            "appointments.updated",
            unit: "appointments",
            description: "Number of successfully updated appointments.");

        _deletedCounter = meter.CreateCounter<long>(
            "appointments.deleted",
            unit: "appointments",
            description: "Number of successfully deleted appointments.");

        _operationDuration = meter.CreateHistogram<double>(
            "appointments.operation.duration",
            unit: "ms",
            description: "Duration of appointment service operations.");

        _ = meter.CreateObservableGauge<long>(
            "appointments.scheduled.current",
            () => Interlocked.Read(ref _scheduledAppointments),
            unit: "appointments",
            description: "Current number of scheduled appointments.");
    }

    public async Task<T> MeasureAsync<T>(
        string operation,
        Func<Task<T>> action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(action);

        var startedAt = Stopwatch.GetTimestamp();
        var result = "success";

        try
        {
            return await action();
        }
        catch
        {
            result = "failure";
            throw;
        }
        finally
        {
            _operationDuration.Record(
                Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds,
                new KeyValuePair<string, object?>("operation", operation),
                new KeyValuePair<string, object?>("result", result));
        }
    }

    public async Task MeasureAsync(
        string operation,
        Func<Task> action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(action);

        var startedAt = Stopwatch.GetTimestamp();
        var result = "success";

        try
        {
            await action();
        }
        catch
        {
            result = "failure";
            throw;
        }
        finally
        {
            _operationDuration.Record(
                Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds,
                new KeyValuePair<string, object?>("operation", operation),
                new KeyValuePair<string, object?>("result", result));
        }
    }

    public void RecordCreated(string status)
    {
        _createdCounter.Add(
            1,
            new KeyValuePair<string, object?>(
                "appointment.status",
                NormalizeStatus(status)));
    }

    public void RecordUpdated(string status)
    {
        _updatedCounter.Add(
            1,
            new KeyValuePair<string, object?>(
                "appointment.status",
                NormalizeStatus(status)));
    }

    public void RecordDeleted(string status)
    {
        _deletedCounter.Add(
            1,
            new KeyValuePair<string, object?>(
                "appointment.status",
                NormalizeStatus(status)));
    }

    public void InitializeScheduledAppointments(long count)
    {
        Interlocked.Exchange(
            ref _scheduledAppointments,
            Math.Max(0, count));
    }

    public void ChangeScheduledAppointments(long delta)
    {
        ChangeCount(ref _scheduledAppointments, delta);
    }

    private static string NormalizeStatus(string? status)
    {
        if (string.Equals(
                status,
                AppointmentStatuses.Scheduled,
                StringComparison.OrdinalIgnoreCase))
        {
            return AppointmentStatuses.Scheduled;
        }

        if (string.Equals(
                status,
                AppointmentStatuses.Completed,
                StringComparison.OrdinalIgnoreCase))
        {
            return AppointmentStatuses.Completed;
        }

        if (string.Equals(
                status,
                AppointmentStatuses.Cancelled,
                StringComparison.OrdinalIgnoreCase))
        {
            return AppointmentStatuses.Cancelled;
        }

        return "Other";
    }

    private static void ChangeCount(
        ref long value,
        long delta)
    {
        if (delta == 0)
        {
            return;
        }

        while (true)
        {
            var current = Interlocked.Read(ref value);
            var next = Math.Max(0, current + delta);

            if (Interlocked.CompareExchange(
                    ref value,
                    next,
                    current) == current)
            {
                return;
            }
        }
    }
}
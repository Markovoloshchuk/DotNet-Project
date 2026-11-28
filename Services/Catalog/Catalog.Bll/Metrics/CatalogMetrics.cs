using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Catalog.Bll.Metrics;

public sealed class CatalogMetrics
{
    private const string MeterName = "Catalog.Api";

    private readonly Counter<long> _createdCounter;
    private readonly Counter<long> _updatedCounter;
    private readonly Counter<long> _deletedCounter;
    private readonly Histogram<double> _operationDuration;

    private long _activeMedicalServices;

    public CatalogMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(MeterName);

        _createdCounter = meter.CreateCounter<long>(
            "catalog.medical_services.created",
            unit: "services",
            description: "Number of successfully created medical services.");

        _updatedCounter = meter.CreateCounter<long>(
            "catalog.medical_services.updated",
            unit: "services",
            description: "Number of successfully updated medical services.");

        _deletedCounter = meter.CreateCounter<long>(
            "catalog.medical_services.deleted",
            unit: "services",
            description: "Number of successfully deleted medical services.");

        _operationDuration = meter.CreateHistogram<double>(
            "catalog.operation.duration",
            unit: "ms",
            description: "Duration of catalog service operations.");

        _ = meter.CreateObservableGauge<long>(
            "catalog.medical_services.active.current",
            () => Interlocked.Read(ref _activeMedicalServices),
            unit: "services",
            description: "Current number of active medical services.");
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

    public void RecordCreated(bool isActive)
    {
        _createdCounter.Add(
            1,
            new KeyValuePair<string, object?>("service.active", isActive));
    }

    public void RecordUpdated(bool isActive)
    {
        _updatedCounter.Add(
            1,
            new KeyValuePair<string, object?>("service.active", isActive));
    }

    public void RecordDeleted(bool isActive)
    {
        _deletedCounter.Add(
            1,
            new KeyValuePair<string, object?>("service.active", isActive));
    }

    public void InitializeActiveMedicalServices(long count)
    {
        Interlocked.Exchange(
            ref _activeMedicalServices,
            Math.Max(0, count));
    }

    public void ChangeActiveMedicalServices(long delta)
    {
        ChangeCount(ref _activeMedicalServices, delta);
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
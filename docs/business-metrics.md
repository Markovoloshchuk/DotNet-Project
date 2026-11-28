# Business Metrics

## Meter-и

| Service | Meter |
|---|---|
| Appointments | `Appointments.Api` |
| Catalog | `Catalog.Api` |
| Resilience | `Polly` |

All custom instruments are created through `IMeterFactory`.
Metrics classes are registered as Singleton.

## Appointments

| Metric | Type | Description |
|---|---|---|
| `appointments.created` | Counter<long> | Successfully created appointments |
| `appointments.updated` | Counter<long> | Successfully updated appointments |
| `appointments.deleted` | Counter<long> | Successfully deleted appointments |
| `appointments.operation.duration` | Histogram<double> | Operation duration in milliseconds |
| `appointments.scheduled.current` | ObservableGauge<long> | Current number of Scheduled appointments |

Counter tag:
- `appointment.status`: Scheduled, Completed, Cancelled, Other.

Histogram tags:
- `operation`: get_all, get_by_id, create, update, delete.
- `result`: success, failure.

The current domain does not have a separate appointment confirmation operation.
Therefore, no artificial `appointments.confirmed` counter is introduced.

## Catalog

| Metric | Type | Description |
|---|---|---|
| `catalog.medical_services.created` | Counter<long> | Successfully created medical services |
| `catalog.medical_services.updated` | Counter<long> | Successfully updated medical services |
| `catalog.medical_services.deleted` | Counter<long> | Successfully deleted medical services |
| `catalog.operation.duration` | Histogram<double> | Operation duration in milliseconds |
| `catalog.medical_services.active.current` | ObservableGauge<long> | Current number of active medical services |

Counter tag:
- `service.active`: true or false.

Histogram tags:
- `operation`: get_all, get_by_id, search, get_top_by_price, create, update, delete.
- `result`: success, failure.

## Gauge initialization

The initial gauge values are loaded from the database during application startup.
After initialization, successful create, update and delete operations update the
in-memory gauge values.

The gauges are process-local. Changes made directly in the database outside
the application are reflected after the next application restart.

## Cardinality

Metric tags intentionally exclude appointment IDs, service IDs, patient IDs,
request IDs and other unique identifiers.

Only bounded dimensions such as operation, result, status and active state
are used.

# Health Checks

## Endpoints

| Endpoint | Purpose | Tags |
|---|---|---|
| `/health/live` | Checks only that the process is running | `live` |
| `/health/ready` | Checks service dependencies | `ready` |
| `/health` | Aspire HTTP health check endpoint (Development only) | `ready` |

Health endpoints return JSON with:
- Overall status.
- Total execution duration.
- Individual check names and statuses.
- Individual check durations.
- Descriptions and diagnostic data.

Health checks for SQL Server and MongoDB use both `ready` and
`database` tags. The additional `database` tag identifies checks
that validate the application's persistent data stores.

Redis checks use the `ready` tag because Redis is an optional cache,
not a primary database dependency.

HTTP status mapping:

| Health status | HTTP status |
|---|---|
| Healthy | 200 |
| Degraded | 200 |
| Unhealthy | 503 |

## Appointments API

| Check | Dependency | Timeout | Tags | Failure status |
|---|---|---:|---|---|
| `appointments-sql` | SQL Server | 5 s | `ready`, `database` | Unhealthy |

The gRPC Health Checking Protocol reports readiness based on checks
tagged `ready`.

## Catalog API

| Check | Dependency | Timeout | Tags | Failure status |
|---|---|---:|---|---|
| `catalog-sql` | SQL Server | 5 s | `ready`, `database` | Unhealthy |
| `catalog-redis` | Redis | 5 s | `ready` | Degraded |

Redis is an optional cache dependency. Its unavailability does not make
the Catalog service unhealthy.

The gRPC Health Checking Protocol reports readiness based on checks
tagged `ready`. A Redis Degraded result does not cause gRPC NotServing.

## Feedback API

| Check | Dependency | Timeout | Tags | Failure status |
|---|---|---:|---|---|
| `feedback-mongodb` | MongoDB | 5 s | `ready`, `database` | Unhealthy |

## Aggregator

| Check | Dependency | Timeout | Tags | Failure status |
|---|---|---:|---|---|
| `appointments-grpc` | Appointments gRPC Health | 2 s | `ready` | Unhealthy |
| `catalog-grpc` | Catalog gRPC Health | 2 s | `ready` | Unhealthy |
| `aggregator-redis` | Redis | 5 s | `ready` | Degraded |

gRPC dependency checks use the standard gRPC Health Checking Protocol.
The RPC deadline is two seconds. RpcException results in Unhealthy.

Feedback is optional and is not included in Aggregator readiness.

## API Gateway

The Gateway exposes the shared liveness and readiness endpoints.
Its readiness is based on the running process; upstream dependencies
are orchestrated through Aspire resource dependencies.

## Aspire orchestration

Each project resource uses `WithHttpHealthCheck("/health")`.

`WaitFor` dependencies wait for the corresponding resource health check.
Redis remains optional and is not a WaitFor dependency of Catalog or Aggregator.

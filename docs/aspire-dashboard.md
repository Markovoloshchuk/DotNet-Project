# Aspire Dashboard — Observability Verification

## Environment

- .NET 10
- .NET Aspire 13.6.5
- OpenTelemetry 1.17.0
- Polly resilience telemetry
- Aspire Dashboard

## Resources

The Dashboard is used to monitor:

- Appointments API
- Catalog API
- Feedback API
- Aggregator
- API Gateway
- SQL Server
- MongoDB
- Redis

## Resilience metrics

The following Polly instruments are inspected:

- `resilience.polly.strategy.events`
- `resilience.polly.strategy.attempt.duration`
- `resilience.polly.pipeline.duration`

Event filters:

- `event.name = OnRetry`
- `event.name = OnCircuitOpened`
- `event.name = OnCircuitClosed`

Pipeline filter:

- `pipeline.name`

The Feedback HTTP client is used to demonstrate Polly retries
and circuit breaker behavior.

gRPC retries are configured separately through gRPC ServiceConfig.

## Distributed tracing

Traces are inspected to follow requests through Aggregator
and its downstream dependencies.

Failed requests are compared with successful requests.

## Structured logs

Logs are inspected using the `CorrelationId` property.

The application logs include:

- HTTP request started/completed events
- gRPC client call results
- gRPC server call results
- Catalog Circuit Breaker state transitions
- Polly resilience events

## Business metrics

The following custom metrics are inspected:

- `appointments.created`
- `appointments.operation.duration`
- `appointments.scheduled.current`
- `catalog.medical_services.created`
- `catalog.operation.duration`
- `catalog.medical_services.active.current`

## Health and resource status

The Dashboard is used to verify:

- Resource startup and health status
- SQL Server dependency health
- MongoDB dependency health
- Redis degraded readiness
- Resource restart behavior

Redis is an optional cache dependency. Its outage should result
in Degraded readiness, not Unhealthy application status.

## Evidence

Screenshots to attach to the practical assignment report:

1. Aspire Dashboard Resources overview.
2. Polly `OnRetry` event.
3. Polly `OnCircuitOpened` event or corresponding structured log.
4. Polly pipeline and attempt duration metrics.
5. Distributed trace through Aggregator.
6. Structured logs filtered by CorrelationId.
7. Business metric from Appointments or Catalog.
8. Redis outage with Degraded readiness.
9. Resource status after recovery.

# Resilience Policies

## Aggregator client policies

| Client | Protocol | Max Attempts | Retryable Status | Timeout | Circuit Breaker |
|---|---|---:|---|---|---|
| Appointments | gRPC | 3 | Unavailable | 5 s | Default HTTP transport policy |
| Catalog | gRPC | 5 | Unavailable | 5 s | Failure ratio 25%, minimum throughput 3, sampling 20 s, break 10 s |
| Feedback | HTTP | 2 (1 retry) | HTTP 5xx, 408, 429 and network errors | 1.5 s per attempt, 4 s total | Failure ratio 50%, minimum throughput 3, sampling 10 s, break 5 s |

## Appointments

Appointments provides required appointment information.

The gRPC client uses three total attempts with exponential backoff.
Only Unavailable responses are retried.

The primary appointment request does not use partial fallback:
if the Appointments service remains unavailable after retries,
the Aggregator returns an appropriate gateway error.

## Catalog

Catalog is an important dependency that provides medical service information.

Its gRPC client uses up to five total attempts.
The initial retry delay is 150 ms, the maximum delay is 1 second,
and the backoff multiplier is 2.

A dedicated Polly Circuit Breaker protects Catalog calls:

- Failure ratio: 25%.
- Minimum throughput: 3 calls.
- Sampling duration: 20 seconds.
- Break duration: 10 seconds.
- Handled statuses: Unavailable and DeadlineExceeded.

The circuit breaker evaluates the final result of a logical gRPC call,
after the gRPC retry policy has completed.

The OnOpened, OnClosed and OnHalfOpened transitions are logged.

## Feedback

Feedback provides optional review information.

Its HTTP client uses one retry with exponential backoff and jitter.
Unsafe HTTP methods are excluded from retries.

Timeout settings:

- Attempt timeout: 1.5 seconds.
- Total request timeout: 4 seconds.
- Retry delay: 200 ms.

Its circuit breaker has a 50% failure threshold,
minimum throughput of 3 calls and a 5-second break duration.

If Feedback is unavailable, the Aggregator returns a partial response.

## Common HTTP resilience

Platform.ServiceDefaults registers Standard Resilience Handler
for all HttpClient instances.

Automatic retries are disabled for POST, PUT, PATCH, DELETE and CONNECT.
The gRPC clients use protocol-level retry policies through ServiceConfig.

This prevents HTTP-level retries from duplicating gRPC operations.

## Parameter justification

The minimum throughput is reduced for the development environment
so that Circuit Breaker transitions can be demonstrated with
a small number of requests.

Sampling durations are longer than twice the individual attempt timeout.

The total timeout is greater than the time budget required
for the configured attempts and retry delays.

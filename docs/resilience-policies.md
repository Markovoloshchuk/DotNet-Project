
# Resilience Policies

## Aggregator client policies

| Client | Protocol | Max Attempts | Retryable Status | Timeout | Circuit Breaker |
|---|---|---:|---|---|---|
| Appointments | gRPC | 3 | Unavailable | 5 s RPC deadline | No dedicated Circuit Breaker |
| Catalog | gRPC | 5 | Unavailable | 5 s RPC deadline | Failure ratio 25%, minimum throughput 3, sampling 20 s, break 10 s |
| Feedback | HTTP | 2 (1 retry) | Transient HTTP errors and network failures | 1.5 s per attempt, 4 s total | Failure ratio 50%, minimum throughput 3, sampling 10 s, break 5 s |

## Critical and non-critical dependencies

The Aggregator uses different resilience strategies depending on the
business importance of each downstream service.

### Appointments — required dependency

Appointments provides the primary appointment information.

The gRPC client uses three total attempts with exponential backoff.
Only Unavailable responses are retried.

The RPC deadline is five seconds.

If Appointments remains unavailable after retries, the Aggregator
returns an appropriate gateway error.

### Catalog — required dependency

Catalog provides medical service information required to build
a complete aggregation response.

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

Catalog is a required dependency. If Catalog fails or its Circuit Breaker
is open, the Aggregator does not return a successful partial response.
It reports the dependency failure as HTTP 502 or HTTP 504.

### Feedback — optional dependency

Feedback provides additional review information and is not required
to construct the primary aggregation response.

Its HTTP client uses one retry with exponential backoff and jitter.
Unsafe HTTP methods are excluded from retries.

Timeout settings:

- Attempt timeout: 1.5 seconds.
- Total request timeout: 4 seconds.
- Retry delay: 200 ms.

Its Circuit Breaker has:

- Failure ratio: 50%.
- Minimum throughput: 3 calls.
- Sampling duration: 10 seconds.
- Break duration: 5 seconds.

If Feedback is unavailable, the Aggregator returns a partial response
with a warning. The partial response is not cached.

## Common HTTP resilience

Platform.ServiceDefaults registers a Standard Resilience Handler
for HttpClient instances.

Automatic retries are disabled for unsafe HTTP methods, including
POST, PUT, PATCH, DELETE and CONNECT.

The Feedback client removes the default resilience handlers and
registers its service-specific Standard Resilience Handler.

The gRPC clients use protocol-level retry policies through ServiceConfig.
They do not use the HTTP retry policy as their gRPC retry mechanism.

## Parameter justification

The minimum throughput is reduced for the development environment
so that Circuit Breaker transitions can be demonstrated with
a small number of requests.

Catalog is treated as a critical dependency:
it receives more retry attempts and has a lower failure-ratio threshold
and longer break duration.

Feedback is non-critical:
it receives only one retry and a shorter Circuit Breaker break duration.
Its failure does not prevent the Aggregator from returning the primary data.

The Catalog sampling duration is 20 seconds, which is greater than
twice the five-second RPC deadline.

The Feedback sampling duration is 10 seconds, which is greater than
twice the 1.5-second attempt timeout.

The Feedback total timeout is greater than the time budget required
for two attempts and the retry delay.

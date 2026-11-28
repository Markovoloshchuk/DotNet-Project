
using Grpc.Core;
using Polly;
using Polly.CircuitBreaker;

namespace Platform.Aggregator.Resilience;

public sealed class CatalogGrpcCircuitBreaker
{
    private readonly ResiliencePipeline _pipeline;

    public CatalogGrpcCircuitBreaker(
        ILogger<CatalogGrpcCircuitBreaker> logger)
    {
        var options = new CircuitBreakerStrategyOptions
        {
            Name = "catalog-grpc-circuit-breaker",

            // Open the circuit when at least 25% of calls fail.
            FailureRatio = 0.25,

            // Minimum number of calls in the sampling window.
            MinimumThroughput = 3,

            // Sampling period must be >= 2x the gRPC call timeout.
            SamplingDuration = TimeSpan.FromSeconds(20),

            // How long the circuit stays open.
            BreakDuration = TimeSpan.FromSeconds(10),

            // Count only transient gRPC failures.
            ShouldHandle = new PredicateBuilder()
                .Handle<RpcException>(exception =>
                    exception.StatusCode == StatusCode.Unavailable
                    || exception.StatusCode == StatusCode.DeadlineExceeded),

            // Circuit breaker opened.
            OnOpened = args =>
            {
                logger.LogWarning(
                    "Catalog gRPC Circuit Breaker OPENED. " +
                    "Break duration: {BreakDuration}.",
                    args.BreakDuration);

                return ValueTask.CompletedTask;
            },

            // Circuit breaker closed.
            OnClosed = _ =>
            {
                logger.LogInformation(
                    "Catalog gRPC Circuit Breaker CLOSED. " +
                    "Normal requests are enabled again.");

                return ValueTask.CompletedTask;
            },

            // Circuit breaker entered half-open state.
            OnHalfOpened = _ =>
            {
                logger.LogWarning(
                    "Catalog gRPC Circuit Breaker HALF-OPEN. " +
                    "A test request will check service availability.");

                return ValueTask.CompletedTask;
            }
        };

        _pipeline = new ResiliencePipelineBuilder()
            .AddCircuitBreaker(options)
            .Build();
    }

    public ValueTask<T> ExecuteAsync<T>(
        Func<CancellationToken, ValueTask<T>> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);

        return _pipeline.ExecuteAsync(
            operation,
            cancellationToken);
    }
}

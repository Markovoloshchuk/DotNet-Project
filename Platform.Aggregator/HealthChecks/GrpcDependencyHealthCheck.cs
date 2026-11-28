using Grpc.Core;
using Grpc.Health.V1;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Platform.Aggregator.HealthChecks;

public sealed class GrpcDependencyHealthCheck : IHealthCheck
{
    private readonly Health.HealthClient _client;
    private readonly string _dependencyName;

    public GrpcDependencyHealthCheck(
        Health.HealthClient client,
        string dependencyName)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(dependencyName);

        _client = client;
        _dependencyName = dependencyName;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.CheckAsync(
                new HealthCheckRequest
                {
                    Service = string.Empty
                },
                deadline: DateTime.UtcNow.AddSeconds(2),
                cancellationToken: cancellationToken);

            if (response.Status ==
                HealthCheckResponse.Types.ServingStatus.Serving)
            {
                return HealthCheckResult.Healthy(
                    $"{_dependencyName} reports SERVING.");
            }

            return HealthCheckResult.Unhealthy(
                $"{_dependencyName} reports {response.Status}.");
        }
        catch (RpcException exception)
        {
            return HealthCheckResult.Unhealthy(
                $"{_dependencyName} gRPC health check failed: " +
                $"{exception.StatusCode}.",
                exception);
        }
    }
}
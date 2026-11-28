
using Grpc.Core;
using Grpc.Net.Client.Configuration;

namespace Platform.Aggregator.Resilience;

public static class GrpcResiliencePolicies
{
    // Appointments: 3 attempts total
    // (1 initial call + up to 2 retries).
    public static ServiceConfig CreateAppointmentsServiceConfig()
    {
        return CreateServiceConfig(
            maxAttempts: 3,
            initialBackoff: TimeSpan.FromMilliseconds(150),
            maxBackoff: TimeSpan.FromMilliseconds(750));
    }

    // Catalog: 5 attempts total
    // (1 initial call + up to 4 retries).
    public static ServiceConfig CreateCatalogServiceConfig()
    {
        return CreateServiceConfig(
            maxAttempts: 5,
            initialBackoff: TimeSpan.FromMilliseconds(150),
            maxBackoff: TimeSpan.FromSeconds(1));
    }

    private static ServiceConfig CreateServiceConfig(
        int maxAttempts,
        TimeSpan initialBackoff,
        TimeSpan maxBackoff)
    {
        var retryPolicy = new RetryPolicy
        {
            MaxAttempts = maxAttempts,
            InitialBackoff = initialBackoff,
            MaxBackoff = maxBackoff,
            BackoffMultiplier = 2.0
        };

        // Retry only transient gRPC Unavailable errors.
        retryPolicy.RetryableStatusCodes.Add(
            StatusCode.Unavailable);

        return new ServiceConfig
        {
            MethodConfigs =
            {
                new MethodConfig
                {
                    // Apply policy to current read-only gRPC methods.
                    Names = { MethodName.Default },

                    RetryPolicy = retryPolicy
                }
            }
        };
    }
}

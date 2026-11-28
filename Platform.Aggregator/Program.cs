using Appointments.Api.Grpc.Contracts;
using Catalog.Api.Grpc.Contracts;
using Grpc.Health.V1;
using Grpc.Net.ClientFactory;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Http.Resilience;
using Platform.Aggregator.Clients;
using Platform.Aggregator.HealthChecks;
using Platform.Aggregator.Resilience;
using Platform.Aggregator.Services;
using Platform.ServiceDefaults;
using Platform.ServiceDefaults.Observability;
using Polly;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Redis distributed cache.
builder.AddRedisDistributedCache("redis");

// Controllers.
builder.Services.AddControllers();

// Swagger.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// ProblemDetails.
builder.Services.AddProblemDetails();

// gRPC service addresses.
// gRPC requires a regular HTTP or HTTPS URI.
// Aspire injects physical endpoints through service references.
var appointmentsAddress = GetGrpcServiceAddress(
    builder.Configuration,
    "appointments-api");

var catalogAddress = GetGrpcServiceAddress(
    builder.Configuration,
    "catalog-api");

// Feedback uses HTTP, so Aspire Service Discovery URI is supported.
var feedbackAddress = GetServiceAddress(
    builder.Configuration,
    "Services:Feedback");

const string appointmentsHealthClientName =
    "appointments-health";

const string catalogHealthClientName =
    "catalog-health";

// Catalog gRPC Circuit Breaker.
builder.Services.AddSingleton<CatalogGrpcCircuitBreaker>();

// Appointments gRPC client.
// RetryPolicy: 3 attempts total.
builder.Services
    .AddGrpcClient<AppointmentsGrpc.AppointmentsGrpcClient>(
        options =>
        {
            options.Address = appointmentsAddress;
        })
    .AddInterceptor<GrpcClientTracingInterceptor>()
    .ConfigureChannel(channelOptions =>
    {
        channelOptions.ServiceConfig =
            GrpcResiliencePolicies.CreateAppointmentsServiceConfig();
    });

// Catalog gRPC client.
// RetryPolicy: 5 attempts total.
builder.Services
    .AddGrpcClient<CatalogGrpc.CatalogGrpcClient>(
        options =>
        {
            options.Address = catalogAddress;
        })
    .AddInterceptor<GrpcClientTracingInterceptor>()
    .ConfigureChannel(channelOptions =>
    {
        channelOptions.ServiceConfig =
            GrpcResiliencePolicies.CreateCatalogServiceConfig();
    });

// gRPC Health Check clients.
builder.Services
    .AddGrpcClient<Health.HealthClient>(
        appointmentsHealthClientName,
        options =>
        {
            options.Address = appointmentsAddress;
        });

builder.Services
    .AddGrpcClient<Health.HealthClient>(
        catalogHealthClientName,
        options =>
        {
            options.Address = catalogAddress;
        });

// Feedback HTTP client.
// Remove the globally configured resilience handler before
// registering the service-specific resilience policy.
#pragma warning disable EXTEXP0001
builder.Services
    .AddHttpClient<FeedbackClient>(client =>
    {
        client.BaseAddress = feedbackAddress;
    })
    .RemoveAllResilienceHandlers()
    .AddStandardResilienceHandler(options =>
    {
        // One retry for the non-critical service.
        options.Retry.MaxRetryAttempts = 1;

        options.Retry.Delay =
            TimeSpan.FromMilliseconds(200);

        options.Retry.BackoffType =
            DelayBackoffType.Exponential;

        options.Retry.UseJitter = true;

        // Retry only safe/idempotent HTTP methods.
        options.Retry.DisableForUnsafeHttpMethods();

        // Total request timeout, including retries.
        options.TotalRequestTimeout.Timeout =
            TimeSpan.FromSeconds(4);

        // Timeout for one individual attempt.
        options.AttemptTimeout.Timeout =
            TimeSpan.FromMilliseconds(1500);

        // Circuit Breaker for optional Feedback.
        options.CircuitBreaker.FailureRatio = 0.5;

        options.CircuitBreaker.MinimumThroughput = 3;

        options.CircuitBreaker.SamplingDuration =
            TimeSpan.FromSeconds(10);

        options.CircuitBreaker.BreakDuration =
            TimeSpan.FromSeconds(5);
    });
#pragma warning restore EXTEXP0001

// Aggregator Health Checks.
var healthChecks = builder.Services.AddHealthChecks();

// Appointments gRPC health check.
healthChecks.Add(
    new HealthCheckRegistration(
        "appointments-grpc",
        serviceProvider =>
            new GrpcDependencyHealthCheck(
                serviceProvider
                    .GetRequiredService<GrpcClientFactory>()
                    .CreateClient<Health.HealthClient>(
                        appointmentsHealthClientName),
                "Appointments API"),
        failureStatus: HealthStatus.Unhealthy,
        tags: ["ready"],
        timeout: TimeSpan.FromSeconds(2)));

// Catalog gRPC health check.
healthChecks.Add(
    new HealthCheckRegistration(
        "catalog-grpc",
        serviceProvider =>
            new GrpcDependencyHealthCheck(
                serviceProvider
                    .GetRequiredService<GrpcClientFactory>()
                    .CreateClient<Health.HealthClient>(
                        catalogHealthClientName),
                "Catalog API"),
        failureStatus: HealthStatus.Unhealthy,
        tags: ["ready"],
        timeout: TimeSpan.FromSeconds(2)));

// Redis is optional, so an outage degrades readiness
// but does not make the Aggregator unhealthy.
var redisConnectionString =
    builder.Configuration.GetConnectionString("redis");

if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    healthChecks.AddRedis(
        redisConnectionString,
        name: "aggregator-redis",
        failureStatus: HealthStatus.Degraded,
        tags: ["ready"],
        timeout: TimeSpan.FromSeconds(5));
}
else
{
    healthChecks.AddCheck(
        "aggregator-redis",
        () => HealthCheckResult.Degraded(
            "Redis connection string is not configured."),
        tags: ["ready"]);
}

// Aggregation service.
builder.Services.AddScoped<AppointmentAggregationService>();

var app = builder.Build();

// Correlation ID.
app.UseMiddleware<CorrelationIdMiddleware>();

// Exception handling.
app.UseExceptionHandler();

// Swagger.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

// Shared health endpoints.
app.MapDefaultEndpoints();

app.Run();


// Resolves an actual endpoint injected by Aspire.
// gRPC does not support the composite https+http scheme.
static Uri GetGrpcServiceAddress(
    IConfiguration configuration,
    string serviceName)
{
    var httpsKey = $"services:{serviceName}:https:0";
    var httpKey = $"services:{serviceName}:http:0";

    // Prefer HTTPS, use HTTP only as a fallback.
    var value =
        configuration[httpsKey]
        ?? configuration[httpKey];

    if (string.IsNullOrWhiteSpace(value))
    {
        throw new InvalidOperationException(
            $"No Aspire endpoint was found for '{serviceName}'. " +
            $"Expected configuration key '{httpsKey}' or '{httpKey}'. " +
            "Check WithReference in Platform.AppHost.");
    }

    if (!Uri.TryCreate(
            value,
            UriKind.Absolute,
            out var address))
    {
        throw new InvalidOperationException(
            $"The Aspire endpoint for '{serviceName}' is invalid: {value}");
    }

    if (address.Scheme != Uri.UriSchemeHttps
        && address.Scheme != Uri.UriSchemeHttp)
    {
        throw new InvalidOperationException(
            $"Unsupported gRPC endpoint scheme '{address.Scheme}'. " +
            "Only HTTP and HTTPS are supported.");
    }

    return address;
}


// Returns the configured Service Discovery address.
// Used only by the HTTP Feedback client.
static Uri GetServiceAddress(
    IConfiguration configuration,
    string key)
{
    var value = configuration[key];

    if (string.IsNullOrWhiteSpace(value)
        || !Uri.TryCreate(value, UriKind.Absolute, out var address))
    {
        throw new InvalidOperationException(
            $"Service address '{key}' is missing or invalid.");
    }

    return address;
}
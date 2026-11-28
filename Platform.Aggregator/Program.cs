
using Appointments.Api.Grpc.Contracts;
using Catalog.Api.Grpc.Contracts;
using Microsoft.Extensions.Http.Resilience;
using Platform.Aggregator.Clients;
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

// Service addresses from Aspire Service Discovery.
var appointmentsAddress = GetServiceAddress(
    builder.Configuration,
    "Services:Appointments");

var catalogAddress = GetServiceAddress(
    builder.Configuration,
    "Services:Catalog");

var feedbackAddress = GetServiceAddress(
    builder.Configuration,
    "Services:Feedback");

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

app.MapDefaultEndpoints();

app.Run();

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

using Catalog.Api.Data;
using Catalog.Api.Exceptions;
using Catalog.Api.Filters;
using Catalog.Api.Grpc;
using Catalog.Api.Messaging;
using Catalog.Api.Validators;
using Catalog.Bll;
using Catalog.Bll.Interfaces;
using Catalog.Bll.Metrics;
using Catalog.Dal;
using Catalog.Dal.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Platform.ServiceDefaults;
using Platform.ServiceDefaults.Messaging;
using Platform.ServiceDefaults.Observability;

var builder = WebApplication.CreateBuilder(args);

// Enable HTTP/1.1 and HTTP/2 negotiation on HTTPS endpoints.
builder.WebHost.ConfigureKestrel(options =>
{
    options.ConfigureEndpointDefaults(endpointOptions =>
    {
        endpointOptions.Protocols = HttpProtocols.Http1AndHttp2;
    });
});

builder.AddServiceDefaults();

// RabbitMQ client.
// Aspire registers one IConnection for the application.
builder.AddRabbitMQClient("messaging");

// Automatically declare exchanges, queues and bindings.
builder.Services.AddHostedService<RabbitMqTopologyHostedService>();

// Redis distributed cache.
builder.AddRedisDistributedCache("redis");

// Database connection.
var connectionString =
    builder.Configuration.GetConnectionString("CatalogDb");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Connection string 'CatalogDb' was not found.");
}

// Redis connection string.
var redisConnectionString =
    builder.Configuration.GetConnectionString("redis");

// SQL Server and Redis Health Checks.
var healthChecks = builder.Services.AddHealthChecks();

healthChecks.AddSqlServer(
    connectionString,
    name: "catalog-sql",
    failureStatus: HealthStatus.Unhealthy,
    tags: ["ready", "database"],
    timeout: TimeSpan.FromSeconds(5));

if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    healthChecks.AddRedis(
        redisConnectionString,
        name: "catalog-redis",
        failureStatus: HealthStatus.Degraded,
        tags: ["ready"],
        timeout: TimeSpan.FromSeconds(5));
}
else
{
    healthChecks.AddCheck(
        "catalog-redis",
        () => HealthCheckResult.Degraded(
            "Redis connection string is not configured."),
        tags: ["ready"]);
}

// Entity Framework Core + SQL command logging.
builder.Services.AddDbContext<CatalogDbContext>(
    (serviceProvider, options) =>
    {
        options.UseSqlServer(connectionString);

        var efLogger = serviceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Catalog.EFCore.Database.Command");

        options.LogTo(
            message => efLogger.LogInformation(
                "{EfCoreSqlCommand}",
                message.TrimEnd()),
            new[]
            {
                DbLoggerCategory.Database.Command.Name
            },
            LogLevel.Information);
    });

// Data Access Layer.
builder.Services.AddCatalogDal();

// Business Logic Layer + Cache + AutoMapper + Metrics.
builder.Services.AddCatalogBll(
    builder.Configuration["AutoMapper:LicenseKey"]);

// Register the transactional Outbox publisher.
// It uses the same scoped CatalogDbContext as the Unit of Work.
builder.Services.AddScoped<
    IEventPublisher,
    OutboxEventPublisher>();

// Background service responsible for publishing stored Outbox messages.
// Registered after RabbitMqTopologyHostedService so that
// the topology is initialized before publishing starts.
builder.Services.AddHostedService<
    OutboxPublisherBackgroundService>();

// Database seeder.
builder.Services.AddScoped<CatalogDbSeeder>();

// FluentValidation.
builder.Services.AddValidatorsFromAssemblyContaining<
    CreateMedicalServiceDtoValidator>();

builder.Services.AddScoped<FluentValidationActionFilter>();

// Controllers.
builder.Services.AddControllers(options =>
{
    options.Filters.AddService<FluentValidationActionFilter>();
});

// gRPC with server interceptor.
builder.Services.AddGrpc(options =>
{
    options.Interceptors.Add<GrpcServerLoggingInterceptor>();
});

// gRPC Health Checking Protocol.
// Redis Degraded does not make the gRPC service NotServing.
builder.Services.AddGrpcHealthChecks(options =>
{
    options.Services.Map(
        string.Empty,
        registration => registration.Tags.Contains("ready"));
});

// Global exception handling.
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

// Swagger.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Apply migrations before programmatic seeding.
// Both operations run only in Development.
if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();

    var dbContext = scope.ServiceProvider
        .GetRequiredService<CatalogDbContext>();

    await dbContext.Database.MigrateAsync();

    var seeder = scope.ServiceProvider
        .GetRequiredService<CatalogDbSeeder>();

    await seeder.SeedAsync();
}

// Initialize the Gauge with the actual number of active medical services.
await using (var scope = app.Services.CreateAsyncScope())
{
    var medicalService = scope.ServiceProvider
        .GetRequiredService<IMedicalServiceService>();

    var services = await medicalService.GetAllAsync();

    var activeCount = services.LongCount(service => service.IsActive);

    var metrics = scope.ServiceProvider
        .GetRequiredService<CatalogMetrics>();

    metrics.InitializeActiveMedicalServices(activeCount);
}

// Correlation ID middleware.
app.UseMiddleware<CorrelationIdMiddleware>();

// Global exception handling middleware.
app.UseExceptionHandler();

// Swagger.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// HTTP pipeline.
app.UseHttpsRedirection();

app.UseAuthorization();

// HTTP REST endpoints.
app.MapControllers();

// gRPC endpoints.
app.MapGrpcService<CatalogGrpcService>();

// Standard gRPC Health Checking Protocol endpoint.
app.MapGrpcHealthChecksService();

// Shared health endpoints.
app.MapDefaultEndpoints();

app.Run();
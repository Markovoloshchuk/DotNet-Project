using Catalog.Api.Data;
using Catalog.Api.Exceptions;
using Catalog.Api.Filters;
using Catalog.Api.Grpc;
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
using Microsoft.Extensions.Logging;
using Platform.ServiceDefaults;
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

// Initialize the observable gauge from the current database state.
try
{
    await using var scope = app.Services.CreateAsyncScope();

    var medicalServiceService = scope.ServiceProvider
        .GetRequiredService<IMedicalServiceService>();

    var catalogMetrics = scope.ServiceProvider
        .GetRequiredService<CatalogMetrics>();

    var medicalServices = await medicalServiceService.GetAllAsync();

    var activeCount = medicalServices.LongCount(
        medicalService => medicalService.IsActive);

    catalogMetrics.InitializeActiveMedicalServices(activeCount);

    app.Logger.LogInformation(
        "Initialized active medical services gauge with {Count} services",
        activeCount);
}
catch (Exception exception)
{
    app.Logger.LogWarning(
        exception,
        "Could not initialize the active medical services gauge from the database");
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

app.MapDefaultEndpoints();

app.Run();
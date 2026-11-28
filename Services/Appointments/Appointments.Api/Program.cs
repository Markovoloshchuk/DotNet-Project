using Appointments.Api.Grpc;
using Appointments.Api.Messaging;
using Appointments.Api.Middleware;
using Appointments.Bll;
using Appointments.Bll.Interfaces;
using Appointments.Bll.Metrics;
using Appointments.Domain.Constants;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Diagnostics.HealthChecks;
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

// Connection string.
var connectionString =
    builder.Configuration.GetConnectionString("AppointmentsDb")
    ?? throw new InvalidOperationException(
        "Connection string 'AppointmentsDb' is missing.");

// SQL Server Health Check.
builder.Services
    .AddHealthChecks()
    .AddSqlServer(
        connectionString,
        name: "appointments-sql",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["ready", "database"],
        timeout: TimeSpan.FromSeconds(5));

// Controllers.
builder.Services.AddControllers();

// gRPC with server interceptor.
builder.Services.AddGrpc(options =>
{
    options.Interceptors.Add<GrpcServerLoggingInterceptor>();
});

// gRPC Health Checking Protocol.
builder.Services.AddGrpcHealthChecks(options =>
{
    options.Services.Map(
        string.Empty,
        registration => registration.Tags.Contains("ready"));
});

// Swagger.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// ProblemDetails.
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions["traceId"] =
            context.HttpContext.TraceIdentifier;
    };
});

// Global exception handler.
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

// BLL + DAL + Unit of Work + AutoMapper + Metrics.
builder.Services.AddAppointmentsBll(
    connectionString,
    builder.Configuration["AutoMapper:LicenseKey"]);

// Create local Catalog synchronization tables if they do not exist.
builder.Services.AddHostedService<
    AppointmentsCatalogSchemaHostedService>();

// Scoped business handler.
builder.Services.AddScoped<
    AppointmentsCatalogEventHandler>();

// RabbitMQ consumer.
builder.Services.AddHostedService<
    AppointmentsCatalogConsumer>();

var app = builder.Build();

// Initialize the Gauge with the actual number of scheduled appointments.
await using (var scope = app.Services.CreateAsyncScope())
{
    var appointmentService = scope.ServiceProvider
        .GetRequiredService<IAppointmentService>();

    var appointments = await appointmentService.GetAllAsync();

    var scheduledCount = appointments.LongCount(appointment =>
        string.Equals(
            appointment.Status,
            AppointmentStatuses.Scheduled,
            StringComparison.OrdinalIgnoreCase));

    var metrics = scope.ServiceProvider
        .GetRequiredService<AppointmentMetrics>();

    metrics.InitializeScheduledAppointments(scheduledCount);
}

// Correlation ID middleware.
app.UseMiddleware<CorrelationIdMiddleware>();

// Exception handling.
app.UseExceptionHandler();

// Swagger UI.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

// HTTP REST endpoints.
app.MapControllers();

// gRPC endpoints.
app.MapGrpcService<AppointmentsGrpcService>();

// Standard gRPC Health Checking Protocol endpoint.
app.MapGrpcHealthChecksService();

// Shared health endpoints.
app.MapDefaultEndpoints();

app.Run();
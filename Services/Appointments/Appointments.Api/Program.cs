using Appointments.Api.Grpc;
using Appointments.Api.Middleware;
using Appointments.Bll;
using Appointments.Bll.Interfaces;
using Appointments.Bll.Metrics;
using Appointments.Domain.Constants;
using Microsoft.AspNetCore.Server.Kestrel.Core;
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

// Connection string.
var connectionString =
    builder.Configuration.GetConnectionString("AppointmentsDb")
    ?? throw new InvalidOperationException(
        "Connection string 'AppointmentsDb' is missing.");

// Controllers.
builder.Services.AddControllers();

// gRPC with server interceptor.
builder.Services.AddGrpc(options =>
{
    options.Interceptors.Add<GrpcServerLoggingInterceptor>();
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

var app = builder.Build();

// Initialize the observable gauge from the current database state.
try
{
    await using var scope = app.Services.CreateAsyncScope();

    var appointmentService = scope.ServiceProvider
        .GetRequiredService<IAppointmentService>();

    var appointmentMetrics = scope.ServiceProvider
        .GetRequiredService<AppointmentMetrics>();

    var appointments = await appointmentService.GetAllAsync();

    var scheduledCount = appointments.LongCount(
        appointment => string.Equals(
            appointment.Status,
            AppointmentStatuses.Scheduled,
            StringComparison.OrdinalIgnoreCase));

    appointmentMetrics.InitializeScheduledAppointments(
        scheduledCount);

    app.Logger.LogInformation(
        "Initialized scheduled appointments gauge with {Count} appointments",
        scheduledCount);
}
catch (Exception exception)
{
    app.Logger.LogWarning(
        exception,
        "Could not initialize the scheduled appointments gauge from the database");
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

app.MapDefaultEndpoints();

app.Run();
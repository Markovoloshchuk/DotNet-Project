using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.ServiceDiscovery;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Platform.ServiceDefaults;
using Platform.ServiceDefaults.Authentication;
using Platform.ServiceDefaults.Observability;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using Platform.ServiceDefaults.Messaging;

namespace Microsoft.Extensions.Hosting;

public static class Extensions
{
    private const string HealthEndpointPath = "/health";
    private const string LivenessEndpointPath = "/health/live";
    private const string ReadinessEndpointPath = "/health/ready";

    private const string MongoDbActivitySourceName = "MongoDB.Driver";

    private const string AppointmentsActivitySourceName =
        "Clinic.Appointments";

    private const string CatalogActivitySourceName =
        "Clinic.Catalog";

    private const string FeedbackActivitySourceName =
        "Clinic.Feedback";

    public static TBuilder AddServiceDefaults<TBuilder>(
        this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        ConfigureSerilog(builder);

        builder.ConfigureOpenTelemetry();
        builder.AddDefaultHealthChecks();

        // Enable shared JWT validation only for explicitly configured
        // services. Auth.Api keeps its own Identity/JWT configuration.
        if (builder.Configuration.GetValue<bool>(
                "Jwt:UsePlatformAuthentication"))
        {
            builder.Services.AddPlatformJwtAuthentication(
                builder.Configuration,
                protectControllers: builder.Configuration.GetValue<bool>(
                    "Jwt:ProtectControllers"));
        }

        builder.Services.AddServiceDiscovery();

        // Metrics infrastructure.
        builder.Services.AddMetrics();

        // Shared gRPC interceptors.
        builder.Services.AddSingleton<GrpcServerLoggingInterceptor>();
        builder.Services.AddSingleton<GrpcClientTracingInterceptor>();

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddTransient<CorrelationIdDelegatingHandler>();
        builder.Services.AddTransient<BearerTokenDelegatingHandler>();

        // Standard resilience handler for all HttpClient instances.
        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddHttpMessageHandler<CorrelationIdDelegatingHandler>();
            http.AddHttpMessageHandler<BearerTokenDelegatingHandler>();

            http.AddStandardResilienceHandler(options =>
            {
                // Do not retry POST, PUT, PATCH and DELETE.
                // gRPC retries are configured separately through ServiceConfig.
                options.Retry.DisableForUnsafeHttpMethods();
            });

            http.AddServiceDiscovery();
        });

        return builder;
    }

    private static void ConfigureSerilog<TBuilder>(TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddSerilog(
            (_, loggerConfiguration) =>
            {
                loggerConfiguration
                    .MinimumLevel.Is(
                        builder.Environment.IsDevelopment()
                            ? LogEventLevel.Debug
                            : LogEventLevel.Information)
                    .MinimumLevel.Override(
                        "Microsoft",
                        LogEventLevel.Warning)
                    .MinimumLevel.Override(
                        "Microsoft.Hosting.Lifetime",
                        LogEventLevel.Information)
                    .MinimumLevel.Override(
                        "Microsoft.EntityFrameworkCore",
                        LogEventLevel.Warning)
                    .MinimumLevel.Override(
                        "System.Net.Http.HttpClient",
                        LogEventLevel.Warning)
                    .Enrich.FromLogContext()
                    .Enrich.WithMachineName()
                    .Enrich.WithThreadId()
                    .Enrich.WithProperty(
                        "ServiceName",
                        builder.Environment.ApplicationName)
                    .Enrich.WithProperty(
                        "Environment",
                        builder.Environment.EnvironmentName)
                    .WriteTo.Console(new CompactJsonFormatter());
            },
            writeToProviders: true);
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(
        this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
            logging.ParseStateValues = true;
        });

        var samplingRatioConfiguration =
            builder.Configuration["OpenTelemetry:SamplingRatio"];

        double samplingRatio;

        if (string.IsNullOrWhiteSpace(samplingRatioConfiguration))
        {
            samplingRatio = builder.Environment.IsDevelopment()
                ? 1.0
                : 0.1;
        }
        else if (!double.TryParse(
                     samplingRatioConfiguration,
                     NumberStyles.Float,
                     CultureInfo.InvariantCulture,
                     out samplingRatio))
        {
            throw new InvalidOperationException(
                "OpenTelemetry:SamplingRatio must be a valid number.");
        }

        if (!double.IsFinite(samplingRatio)
            || samplingRatio is < 0 or > 1)
        {
            throw new InvalidOperationException(
                "OpenTelemetry:SamplingRatio must be between 0 and 1.");
        }

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource =>
                resource.AddService(
                    serviceName: builder.Environment.ApplicationName))
            .WithMetrics(metrics =>
            {
                metrics
                    .AddMeter(
                        TelemetryNames.CatalogCacheMeter,
                        TelemetryNames.AppointmentsMeter,
                        TelemetryNames.CatalogMeter,
                        TelemetryNames.PollyMeter)
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddSqlClientInstrumentation();
            })
            .WithTracing(tracing =>
            {
                tracing
                    .SetSampler(
                        new TraceIdRatioBasedSampler(samplingRatio))
                    .AddSource(builder.Environment.ApplicationName)
                    .AddSource(MongoDbActivitySourceName)
                    .AddSource(TelemetryNames.GrpcActivitySource)
                    .AddSource(MessagingTelemetry.ActivitySourceName)

                    // Business ActivitySources.
                    .AddSource(AppointmentsActivitySourceName)
                    .AddSource(CatalogActivitySourceName)
                    .AddSource(FeedbackActivitySourceName)

                    .AddAspNetCoreInstrumentation(options =>
                    {
                        options.Filter = context =>
                            !context.Request.Path.StartsWithSegments(
                                HealthEndpointPath);
                    })
                    .AddHttpClientInstrumentation()
                    .AddSqlClientInstrumentation(options =>
                    {
                        options.RecordException = true;
                    });
            });

        builder.AddOpenTelemetryExporters();

        return builder;
    }

    private static TBuilder AddOpenTelemetryExporters<TBuilder>(
        this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var useOtlpExporter =
            !string.IsNullOrWhiteSpace(
                builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

        if (useOtlpExporter)
        {
            builder.Services
                .AddOpenTelemetry()
                .UseOtlpExporter();
        }

        return builder;
    }

    public static TBuilder AddDefaultHealthChecks<TBuilder>(
        this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks()
            .Add(new HealthCheckRegistration(
                "self",
                _ => new ProcessHealthCheck(),
                failureStatus: HealthStatus.Unhealthy,
                tags: ["live"],
                timeout: TimeSpan.FromMilliseconds(100)));

        return builder;
    }

    public static WebApplication MapDefaultEndpoints(
        this WebApplication app)
    {
        // Liveness checks only the application process.
        app.MapHealthChecks(
            LivenessEndpointPath,
            CreateHealthCheckOptions("live"));

        // Readiness checks registered dependencies.
        app.MapHealthChecks(
            ReadinessEndpointPath,
            CreateHealthCheckOptions("ready"));

        // Aspire AppHost polls /health in Development.
        if (app.Environment.IsDevelopment())
        {
            app.MapHealthChecks(
                HealthEndpointPath,
                CreateHealthCheckOptions("ready"));
        }

        return app;
    }

    private static HealthCheckOptions CreateHealthCheckOptions(
        string requiredTag)
    {
        return new HealthCheckOptions
        {
            Predicate = registration =>
                registration.Tags.Contains(requiredTag),

            ResponseWriter = WriteHealthCheckResponse,

            AllowCachingResponses = false,

            ResultStatusCodes = new Dictionary<HealthStatus, int>
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status200OK,
                [HealthStatus.Unhealthy] =
                    StatusCodes.Status503ServiceUnavailable
            }
        };
    }

    private static Task WriteHealthCheckResponse(
        HttpContext context,
        HealthReport report)
    {
        context.Response.ContentType =
            "application/json; charset=utf-8";

        var response = new
        {
            status = report.Status.ToString(),
            totalDurationMs = report.TotalDuration.TotalMilliseconds,

            checks = report.Entries
                .OrderBy(entry => entry.Key)
                .Select(entry => new
                {
                    name = entry.Key,
                    status = entry.Value.Status.ToString(),
                    description = entry.Value.Description,
                    durationMs = entry.Value.Duration.TotalMilliseconds,

                    errorType = entry.Value.Exception?.GetType().Name,

                    data = entry.Value.Data.ToDictionary(
                        item => item.Key,
                        item => item.Value?.ToString())
                })
        };

        return JsonSerializer.SerializeAsync(
            context.Response.Body,
            response,
            cancellationToken: context.RequestAborted);
    }

    private sealed class ProcessHealthCheck : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                HealthCheckResult.Healthy(
                    "The application process is running."));
        }
    }
}
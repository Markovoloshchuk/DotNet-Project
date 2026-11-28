using Appointments.Bll.Interfaces;
using Appointments.Bll.Mapping;
using Appointments.Bll.Metrics;
using Appointments.Bll.Services;
using Appointments.Dal.UnitOfWork;
using AutoMapper;
using Microsoft.Extensions.DependencyInjection;

namespace Appointments.Bll;

public static class DependencyInjection
{
    public static IServiceCollection AddAppointmentsBll(
        this IServiceCollection services,
        string connectionString,
        string? autoMapperLicenseKey = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        // Unit of Work: one instance per HTTP/gRPC request scope.
        services.AddScoped<IUnitOfWork>(
            _ => new UnitOfWork(connectionString));

        // Metrics are shared by all requests in this service.
        services.AddSingleton<AppointmentMetrics>();

        // Register the actual business service.
        services.AddScoped<AppointmentService>();

        // Decorate the business service with metrics instrumentation.
        services.AddScoped<IAppointmentService>(
            serviceProvider =>
                new MetricsInstrumentedAppointmentService(
                    serviceProvider.GetRequiredService<AppointmentService>(),
                    serviceProvider.GetRequiredService<AppointmentMetrics>()));

        // Other business services.
        services.AddScoped<IPatientService, PatientService>();

        // AutoMapper.
        services.AddAutoMapper(
            cfg =>
            {
                if (!string.IsNullOrWhiteSpace(autoMapperLicenseKey))
                {
                    cfg.LicenseKey = autoMapperLicenseKey;
                }
            },
            typeof(AppointmentMappingProfile));

        return services;
    }
}
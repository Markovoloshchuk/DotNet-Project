using AutoMapper;
using Catalog.Bll.Caching;
using Catalog.Bll.Interfaces;
using Catalog.Bll.Mapping;
using Catalog.Bll.Metrics;
using Catalog.Bll.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Catalog.Bll;

public static class DependencyInjection
{
    public static IServiceCollection AddCatalogBll(
        this IServiceCollection services,
        string? autoMapperLicenseKey = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Local memory cache with a size limit.
        services.AddMemoryCache(options =>
        {
            options.SizeLimit = 1024;
        });

        // Two-level cache service.
        services.AddSingleton<
            ICatalogCacheService,
            CatalogCacheService>();

        // Business metrics.
        services.AddSingleton<CatalogMetrics>();

        // Register the actual business service.
        services.AddScoped<MedicalServiceService>();

        // Decorate the business service with metrics instrumentation.
        services.AddScoped<IMedicalServiceService>(
            serviceProvider =>
                new MetricsInstrumentedMedicalServiceService(
                    serviceProvider.GetRequiredService<MedicalServiceService>(),
                    serviceProvider.GetRequiredService<CatalogMetrics>()));

        // Other business services.
        services.AddScoped<
            IServiceCategoryService,
            ServiceCategoryService>();

        // AutoMapper.
        services.AddAutoMapper(
            cfg =>
            {
                if (!string.IsNullOrWhiteSpace(autoMapperLicenseKey))
                {
                    cfg.LicenseKey = autoMapperLicenseKey;
                }
            },
            typeof(CatalogMappingProfile));

        return services;
    }
}
using Duende.IdentityServer.EntityFramework.DbContexts;
using Duende.IdentityServer.EntityFramework.Mappers;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Platform.IdentityServer.Data;

public static class IdentityServerDbInitializer
{
    public static async Task InitializeAsync(
        IServiceProvider services,
        IConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();

        var applicationDb = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var configurationDb = scope.ServiceProvider
            .GetRequiredService<ConfigurationDbContext>();

        var persistedGrantDb = scope.ServiceProvider
            .GetRequiredService<PersistedGrantDbContext>();

        await applicationDb.Database.MigrateAsync(
            cancellationToken);

        await configurationDb.Database.MigrateAsync(
            cancellationToken);

        await persistedGrantDb.Database.MigrateAsync(
            cancellationToken);

        await InitializeRolesAsync(
            scope.ServiceProvider,
            cancellationToken);

        await InitializeConfigurationAsync(
            configurationDb,
            configuration,
            cancellationToken);
    }

    private static async Task InitializeRolesAsync(
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var roleManager = services
            .GetRequiredService<RoleManager<IdentityRole>>();

        string[] roles =
        [
            "User",
            "Admin",
            "Manager",
            "Guest"
        ];

        foreach (var roleName in roles)
        {
            if (await roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            var result = await roleManager.CreateAsync(
                new IdentityRole(roleName));

            if (!result.Succeeded)
            {
                var errors = string.Join(
                    "; ",
                    result.Errors.Select(error => error.Description));

                throw new InvalidOperationException(
                    $"Unable to create role '{roleName}': {errors}");
            }
        }
    }

    private static async Task InitializeConfigurationAsync(
        ConfigurationDbContext context,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var aggregatorServiceSecret =
            configuration["IdentityServer:AggregatorServiceSecret"];

        if (string.IsNullOrWhiteSpace(aggregatorServiceSecret))
        {
            throw new InvalidOperationException(
                "IdentityServer aggregator client secret is not configured.");
        }

        // Add missing Identity Resources individually.
        foreach (var resource in Config.IdentityResources)
        {
            var exists = await context.IdentityResources
                .AnyAsync(
                    item => item.Name == resource.Name,
                    cancellationToken);

            if (!exists)
            {
                context.IdentityResources.Add(
                    resource.ToEntity());
            }
        }

        // Add missing API Scopes individually.
        foreach (var scope in Config.ApiScopes)
        {
            var exists = await context.ApiScopes
                .AnyAsync(
                    item => item.Name == scope.Name,
                    cancellationToken);

            if (!exists)
            {
                context.ApiScopes.Add(
                    scope.ToEntity());
            }
        }

        // Add missing API Resources individually.
        foreach (var resource in Config.ApiResources)
        {
            var exists = await context.ApiResources
                .AnyAsync(
                    item => item.Name == resource.Name,
                    cancellationToken);

            if (!exists)
            {
                context.ApiResources.Add(
                    resource.ToEntity());
            }
        }

        // Add missing clients individually.
        var configuredClients =
            Config.GetClients(aggregatorServiceSecret);

        foreach (var client in configuredClients)
        {
            var exists = await context.Clients
                .AnyAsync(
                    item => item.ClientId == client.ClientId,
                    cancellationToken);

            if (!exists)
            {
                context.Clients.Add(
                    client.ToEntity());
            }
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
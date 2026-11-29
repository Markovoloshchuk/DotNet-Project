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

        // Apply ApplicationDbContext migrations.
        await applicationDb.Database.MigrateAsync(
            cancellationToken);

        // Apply ConfigurationDbContext migrations.
        await configurationDb.Database.MigrateAsync(
            cancellationToken);

        // Apply PersistedGrantDbContext migrations.
        await persistedGrantDb.Database.MigrateAsync(
            cancellationToken);

        // Initialize ASP.NET Identity roles.
        await InitializeRolesAsync(
            scope.ServiceProvider,
            cancellationToken);

        // Initialize clients, scopes and resources.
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
            "Admin"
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

        if (!await context.IdentityResources.AnyAsync(
                cancellationToken))
        {
            context.IdentityResources.AddRange(
                Config.IdentityResources.Select(
                    resource => resource.ToEntity()));
        }

        if (!await context.ApiScopes.AnyAsync(
                cancellationToken))
        {
            context.ApiScopes.AddRange(
                Config.ApiScopes.Select(
                    scope => scope.ToEntity()));
        }

        if (!await context.ApiResources.AnyAsync(
                cancellationToken))
        {
            context.ApiResources.AddRange(
                Config.ApiResources.Select(
                    resource => resource.ToEntity()));
        }

        if (!await context.Clients.AnyAsync(cancellationToken))
        {
            context.Clients.AddRange(
                Config.GetClients(aggregatorServiceSecret)
                    .Select(client => client.ToEntity()));
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
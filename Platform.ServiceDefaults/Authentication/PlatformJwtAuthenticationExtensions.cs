using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Platform.ServiceDefaults.Authorization;

namespace Platform.ServiceDefaults.Authentication;

public static class PlatformJwtAuthenticationExtensions
{
    public const string PlatformBearerScheme = "PlatformBearer";

    private const string AuthJwtScheme = "AuthJwt";
    private const string DuendeJwtScheme = "DuendeJwt";
    private const string KeycloakJwtScheme = "KeycloakJwt";

    public static IServiceCollection AddPlatformJwtAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        bool protectControllers)
    {
        // ---------------------------------------------------------------------
        // Auth.Api HMAC JWT configuration.
        // ---------------------------------------------------------------------

        var authIssuer = configuration["Jwt:Issuer"];
        var authAudience = configuration["Jwt:Audience"];
        var secretKey = configuration["Jwt:SecretKey"];

        if (string.IsNullOrWhiteSpace(authIssuer))
        {
            throw new InvalidOperationException(
                "Auth.Api JWT issuer is not configured.");
        }

        if (string.IsNullOrWhiteSpace(authAudience))
        {
            throw new InvalidOperationException(
                "Auth.Api JWT audience is not configured.");
        }

        if (string.IsNullOrWhiteSpace(secretKey))
        {
            throw new InvalidOperationException(
                "Auth.Api JWT secret key is not configured.");
        }

        var signingKeyBytes = Encoding.UTF8.GetBytes(secretKey);

        if (signingKeyBytes.Length < 32)
        {
            throw new InvalidOperationException(
                "Auth.Api JWT secret key must contain at least 32 bytes.");
        }

        // ---------------------------------------------------------------------
        // Duende IdentityServer configuration.
        // ---------------------------------------------------------------------

        var duendeAuthority =
            configuration["Authentication:DuendeAuthority"];

        if (string.IsNullOrWhiteSpace(duendeAuthority) ||
            !Uri.TryCreate(
                duendeAuthority,
                UriKind.Absolute,
                out var duendeUri))
        {
            throw new InvalidOperationException(
                "Duende Authority must be configured as an absolute URI.");
        }

        var duendeAudiences = GetAudiences(
            configuration,
            "Authentication:DuendeAudiences");

        if (duendeAudiences.Length == 0)
        {
            throw new InvalidOperationException(
                "At least one Duende audience must be configured.");
        }

        // ---------------------------------------------------------------------
        // Keycloak configuration.
        // ---------------------------------------------------------------------

        var keycloakAuthority =
            configuration["Authentication:KeycloakAuthority"];

        if (string.IsNullOrWhiteSpace(keycloakAuthority) ||
            !Uri.TryCreate(
                keycloakAuthority,
                UriKind.Absolute,
                out var keycloakUri))
        {
            throw new InvalidOperationException(
                "Keycloak Authority must be configured as an absolute URI.");
        }

        var keycloakAudiences = GetAudiences(
            configuration,
            "Authentication:KeycloakAudiences");

        if (keycloakAudiences.Length == 0)
        {
            throw new InvalidOperationException(
                "At least one Keycloak audience must be configured.");
        }

        // ---------------------------------------------------------------------
        // Authentication schemes.
        // ---------------------------------------------------------------------

        var authenticationBuilder = services.AddAuthentication(options =>
        {
            options.DefaultScheme = PlatformBearerScheme;
            options.DefaultAuthenticateScheme = PlatformBearerScheme;
            options.DefaultChallengeScheme = PlatformBearerScheme;
        });

        // Select the correct authentication handler using the JWT issuer.
        authenticationBuilder.AddPolicyScheme(
            PlatformBearerScheme,
            "Platform JWT authentication",
            options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    var authorizationHeader =
                        context.Request.Headers.Authorization.ToString();

                    const string bearerPrefix = "Bearer ";

                    if (!authorizationHeader.StartsWith(
                            bearerPrefix,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return AuthJwtScheme;
                    }

                    var token = authorizationHeader[
                        bearerPrefix.Length..].Trim();

                    if (string.IsNullOrWhiteSpace(token))
                    {
                        return AuthJwtScheme;
                    }

                    try
                    {
                        var handler = new JwtSecurityTokenHandler();

                        if (!handler.CanReadToken(token))
                        {
                            return AuthJwtScheme;
                        }

                        var issuer = handler.ReadJwtToken(token)
                            .Issuer
                            .TrimEnd('/');

                        if (string.Equals(
                                issuer,
                                duendeUri.AbsoluteUri.TrimEnd('/'),
                                StringComparison.OrdinalIgnoreCase))
                        {
                            return DuendeJwtScheme;
                        }

                        if (string.Equals(
                                issuer,
                                keycloakUri.AbsoluteUri.TrimEnd('/'),
                                StringComparison.OrdinalIgnoreCase))
                        {
                            return KeycloakJwtScheme;
                        }
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException
                              or FormatException)
                    {
                        // Invalid tokens are handled by the HMAC
                        // authentication handler and rejected.
                    }

                    return AuthJwtScheme;
                };
            });

        // ---------------------------------------------------------------------
        // Auth.Api: symmetric HMAC JWT.
        // ---------------------------------------------------------------------

        authenticationBuilder.AddJwtBearer(
            AuthJwtScheme,
            options =>
            {
                options.MapInboundClaims = false;
                options.SaveToken = false;

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,

                        IssuerSigningKey =
                            new SymmetricSecurityKey(signingKeyBytes),

                        ValidateIssuer = true,
                        ValidIssuer = authIssuer,

                        ValidateAudience = true,
                        ValidAudience = authAudience,

                        ValidateLifetime = true,
                        RequireExpirationTime = true,
                        RequireSignedTokens = true,

                        ValidAlgorithms =
                        [
                            SecurityAlgorithms.HmacSha256
                        ],

                        ClockSkew = TimeSpan.Zero,

                        NameClaimType = "username",
                        RoleClaimType = "role"
                    };
            });

        // ---------------------------------------------------------------------
        // Duende: asymmetric signing keys discovered through JWKS.
        // ---------------------------------------------------------------------

        authenticationBuilder.AddJwtBearer(
            DuendeJwtScheme,
            options =>
            {
                options.Authority = duendeAuthority;
                options.RequireHttpsMetadata = true;

                options.MapInboundClaims = false;
                options.SaveToken = false;

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,

                        ValidAudiences = duendeAudiences,

                        ValidateLifetime = true,
                        RequireExpirationTime = true,
                        RequireSignedTokens = true,

                        ValidTypes =
                        [
                            "at+jwt"
                        ],

                        ClockSkew = TimeSpan.Zero,

                        NameClaimType = "name",
                        RoleClaimType = "role"
                    };
            });

        // ---------------------------------------------------------------------
        // Keycloak: realm signing keys discovered through JWKS.
        // ---------------------------------------------------------------------

        authenticationBuilder.AddJwtBearer(
            KeycloakJwtScheme,
            options =>
            {
                options.Authority = keycloakAuthority;

                // The local Aspire Keycloak endpoint uses HTTP.
                options.RequireHttpsMetadata =
                    keycloakUri.Scheme == Uri.UriSchemeHttps;

                options.MapInboundClaims = false;
                options.SaveToken = false;

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,

                        ValidAudiences = keycloakAudiences,

                        ValidateLifetime = true,
                        RequireExpirationTime = true,
                        RequireSignedTokens = true,

                        ClockSkew = TimeSpan.Zero,

                        NameClaimType = "preferred_username",
                        RoleClaimType = "role"
                    };

                // Normalize Keycloak realm_access roles as ordinary
                // "role" claims. This keeps the authorization handler
                // independent from Keycloak-specific token structure.
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        var identity =
                            context.Principal?.Identity as ClaimsIdentity;

                        if (identity is null)
                        {
                            return Task.CompletedTask;
                        }

                        AddKeycloakRealmRoles(identity);

                        return Task.CompletedTask;
                    }
                };
            });

        // ---------------------------------------------------------------------
        // Authorization.
        // ---------------------------------------------------------------------

        var authenticatedUserPolicy =
            new AuthorizationPolicyBuilder(
                    PlatformBearerScheme)
                .RequireAuthenticatedUser()
                .Build();

        services.AddAuthorization(options =>
        {
            options.DefaultPolicy = authenticatedUserPolicy;

            // Register all platform permission policies.
            PermissionPolicies.AddPolicies(options);
        });

        services.AddSingleton<
            IAuthorizationHandler,
            PermissionAuthorizationHandler>();

        // Apply authentication to every MVC controller in the
        // protected API projects. Specific permission attributes
        // add finer-grained authorization on top of this policy.
        if (protectControllers)
        {
            services.Configure<MvcOptions>(options =>
            {
                options.Filters.Add(
                    new AuthorizeFilter(authenticatedUserPolicy));
            });
        }

        return services;
    }

    private static string[] GetAudiences(
        IConfiguration configuration,
        string key)
    {
        return (configuration[key] ?? string.Empty)
            .Split(
                [',', ';'],
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries);
    }

    private static void AddKeycloakRealmRoles(
        ClaimsIdentity identity)
    {
        var realmAccess =
            identity.FindFirst("realm_access")?.Value;

        if (string.IsNullOrWhiteSpace(realmAccess))
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(realmAccess);

            if (!document.RootElement.TryGetProperty(
                    "roles",
                    out var roleArray) ||
                roleArray.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var role in roleArray.EnumerateArray())
            {
                if (role.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var roleName = role.GetString();

                if (string.IsNullOrWhiteSpace(roleName))
                {
                    continue;
                }

                if (!identity.HasClaim("role", roleName))
                {
                    identity.AddClaim(
                        new Claim("role", roleName));
                }
            }
        }
        catch (JsonException)
        {
            // A malformed optional claim must not crash authorization.
        }
    }
}
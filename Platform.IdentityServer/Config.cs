using System.Security.Cryptography;
using System.Text;
using Duende.IdentityServer;
using Duende.IdentityServer.Models;

namespace Platform.IdentityServer;

public static class Config
{
    public static IReadOnlyCollection<IdentityResource> IdentityResources =>
    [
        new IdentityResources.OpenId(),
        new IdentityResources.Profile(),
        new IdentityResources.Email()
    ];

    public static IReadOnlyCollection<ApiScope> ApiScopes =>
    [
        new ApiScope("appointments.read", "Read appointments"),
        new ApiScope("appointments.create", "Create appointments"),
        new ApiScope("appointments.update", "Update appointments"),
        new ApiScope("appointments.delete", "Delete appointments"),
        new ApiScope("appointments.approve", "Approve appointments"),
        new ApiScope("appointments.write", "Write appointments"),

        new ApiScope("catalog.read", "Read catalog"),
        new ApiScope("catalog.create", "Create catalog products"),
        new ApiScope("catalog.update", "Update catalog products"),
        new ApiScope("catalog.delete", "Delete catalog products"),
        new ApiScope("catalog.publish", "Publish catalog products"),
        new ApiScope("catalog.write", "Write catalog"),

        new ApiScope("payments.read", "Read payments"),
        new ApiScope("payments.process", "Process payments"),
        new ApiScope("payments.refund", "Refund payments")
    ];

    public static IReadOnlyCollection<ApiResource> ApiResources =>
    [
        new ApiResource("appointments_api", "Appointments API")
        {
            Scopes =
            {
                "appointments.read",
                "appointments.create",
                "appointments.update",
                "appointments.delete",
                "appointments.approve",
                "appointments.write"
            },
            UserClaims = { "role" }
        },

        new ApiResource("catalog_api", "Catalog API")
        {
            Scopes =
            {
                "catalog.read",
                "catalog.create",
                "catalog.update",
                "catalog.delete",
                "catalog.publish",
                "catalog.write"
            },
            UserClaims = { "role" }
        },

        new ApiResource("payments_api", "Payments API")
        {
            Scopes =
            {
                "payments.read",
                "payments.process",
                "payments.refund"
            },
            UserClaims = { "role" }
        }
    ];

    public static IReadOnlyCollection<Client> GetClients(
        string aggregatorServiceSecret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            aggregatorServiceSecret);

        var clientSecretHash = HashSecret(
            aggregatorServiceSecret);

        return
        [
            new Client
            {
                ClientId = "postman",
                ClientName = "Postman API Client",

                AllowedGrantTypes = GrantTypes.Code,

                RequireClientSecret = false,
                RequirePkce = true,
                AllowPlainTextPkce = false,

                RequireConsent = true,

                RedirectUris =
                {
                    "https://oauth.pstmn.io/v1/callback"
                },

                PostLogoutRedirectUris =
                {
                    "https://oauth.pstmn.io/v1/callback"
                },

                AllowedScopes =
                {
                    IdentityServerConstants.StandardScopes.OpenId,
                    IdentityServerConstants.StandardScopes.Profile,
                    IdentityServerConstants.StandardScopes.Email,

                    "appointments.read",
                    "appointments.create",
                    "appointments.update",
                    "appointments.delete",
                    "appointments.approve",
                    "appointments.write",

                    "catalog.read",
                    "catalog.create",
                    "catalog.update",
                    "catalog.delete",
                    "catalog.publish",
                    "catalog.write",

                    "payments.read",
                    "payments.process",
                    "payments.refund"
                },

                AllowAccessTokensViaBrowser = true,
                AlwaysIncludeUserClaimsInIdToken = true
            },

            new Client
            {
                ClientId = "swagger",
                ClientName = "Swagger UI",

                AllowedGrantTypes = GrantTypes.Code,

                RequireClientSecret = false,
                RequirePkce = true,
                AllowPlainTextPkce = false,

                RequireConsent = true,

                RedirectUris =
                {
                    "https://localhost:7201/swagger/oauth2-redirect.html"
                },

                PostLogoutRedirectUris =
                {
                    "https://localhost:7201/swagger/"
                },

                AllowedCorsOrigins =
                {
                    "https://localhost:7201"
                },

                AllowedScopes =
                {
                    IdentityServerConstants.StandardScopes.OpenId,
                    IdentityServerConstants.StandardScopes.Profile,
                    IdentityServerConstants.StandardScopes.Email,

                    "appointments.read",
                    "appointments.create",
                    "appointments.update",
                    "appointments.delete",
                    "appointments.approve",
                    "appointments.write",

                    "catalog.read",
                    "catalog.create",
                    "catalog.update",
                    "catalog.delete",
                    "catalog.publish",
                    "catalog.write",

                    "payments.read",
                    "payments.process",
                    "payments.refund"
                },

                AllowAccessTokensViaBrowser = true,
                AlwaysIncludeUserClaimsInIdToken = true
            },

            new Client
            {
                ClientId = "aggregator_service",
                ClientName = "Platform Aggregator Service",

                AllowedGrantTypes = GrantTypes.ClientCredentials,

                ClientSecrets =
                {
                    new Secret(clientSecretHash)
                },

                AllowedScopes =
                {
                    "appointments.read",
                    "catalog.read"
                },

                RequireConsent = false
            }
        ];
    }

    private static string HashSecret(string secret)
    {
        var hash = SHA256.HashData(
            Encoding.UTF8.GetBytes(secret));

        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
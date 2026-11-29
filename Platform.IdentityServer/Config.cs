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
        new ApiScope("appointments.write", "Create and update appointments"),

        new ApiScope("catalog.read", "Read catalog products"),
        new ApiScope("catalog.write", "Create and update catalog products"),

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
                "appointments.write"
            },
            UserClaims = { "role" }
        },

        new ApiResource("catalog_api", "Catalog API")
        {
            Scopes =
            {
                "catalog.read",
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
            // Postman public client.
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
                    "appointments.write",

                    "catalog.read",
                    "catalog.write",

                    "payments.read",
                    "payments.process",
                    "payments.refund"
                },

                AllowAccessTokensViaBrowser = true,

                AlwaysIncludeUserClaimsInIdToken = true
            },

            // Swagger public client.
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
                    "appointments.write",

                    "catalog.read",
                    "catalog.write",

                    "payments.read",
                    "payments.process",
                    "payments.refund"
                },

                AllowAccessTokensViaBrowser = true,

                AlwaysIncludeUserClaimsInIdToken = true
            },

            // Machine-to-machine Aggregator client.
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
                    "catalog.read",
                    "payments.read"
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
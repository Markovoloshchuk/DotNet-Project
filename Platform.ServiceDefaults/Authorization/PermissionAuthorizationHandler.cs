using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;

namespace Platform.ServiceDefaults.Authorization;

public sealed class PermissionAuthorizationHandler
    : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        var user = context.User;

        if (user.Identity?.IsAuthenticated != true)
        {
            return Task.CompletedTask;
        }

        // Explicit permission claims have priority.
        if (HasExplicitPermission(
                user,
                requirement.Permission))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var allowedRoles =
            PermissionPolicies.GetAllowedRoles(
                requirement.Permission);

        var userRoles = GetRoles(user);

        // Duende access tokens contain client_id and scope claims.
        // Their scopes must explicitly grant the requested operation.
        if (user.HasClaim(claim =>
                string.Equals(
                    claim.Type,
                    "client_id",
                    StringComparison.Ordinal)))
        {
            if (!HasRequiredDuendeScope(
                    user,
                    requirement.Permission))
            {
                return Task.CompletedTask;
            }

            // Client Credentials represents a machine, not an end user.
            // It is authorized only by the scopes granted to its client.
            var hasUserSubject = user.HasClaim(claim =>
                claim.Type == "sub" ||
                claim.Type == ClaimTypes.NameIdentifier);

            if (!hasUserSubject)
            {
                context.Succeed(requirement);
                return Task.CompletedTask;
            }

            // Interactive Duende users must have an allowed role.
            if (HasAllowedRole(userRoles, allowedRoles))
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }

        // Auth.Api and Keycloak use locally evaluated role permissions.
        if (HasAllowedRole(userRoles, allowedRoles))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }

    private static bool HasExplicitPermission(
        ClaimsPrincipal user,
        string requiredPermission)
    {
        var permissionClaims = user.Claims.Where(claim =>
            string.Equals(
                claim.Type,
                "permission",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                claim.Type,
                "permissions",
                StringComparison.OrdinalIgnoreCase));

        foreach (var claim in permissionClaims)
        {
            var values = claim.Value.Split(
                [' ', ',', ';'],
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries);

            if (values.Contains(
                    requiredPermission,
                    StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasAllowedRole(
        IReadOnlySet<string> userRoles,
        IReadOnlyCollection<string> allowedRoles)
    {
        return allowedRoles.Any(userRoles.Contains);
    }

    private static HashSet<string> GetRoles(
        ClaimsPrincipal user)
    {
        var roles = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var claim in user.Claims)
        {
            if (claim.Type == "role" ||
                claim.Type == "roles" ||
                claim.Type == "realm_roles" ||
                claim.Type == ClaimTypes.Role)
            {
                roles.Add(claim.Value);
            }
        }

        // Keycloak's default realm roles representation is:
        // realm_access: { "roles": ["admin", "manager"] }
        // Keep support for this format as a fallback.
        var realmAccess = user.FindFirst("realm_access")?.Value;

        if (!string.IsNullOrWhiteSpace(realmAccess))
        {
            try
            {
                using var document =
                    JsonDocument.Parse(realmAccess);

                if (document.RootElement.TryGetProperty(
                        "roles",
                        out var roleArray) &&
                    roleArray.ValueKind == JsonValueKind.Array)
                {
                    foreach (var role in roleArray.EnumerateArray())
                    {
                        if (role.ValueKind == JsonValueKind.String)
                        {
                            var roleName = role.GetString();

                            if (!string.IsNullOrWhiteSpace(roleName))
                            {
                                roles.Add(roleName);
                            }
                        }
                    }
                }
            }
            catch (JsonException)
            {
                // Ignore malformed optional role claim.
            }
        }

        return roles;
    }

    private static bool HasRequiredDuendeScope(
        ClaimsPrincipal user,
        string permission)
    {
        var requiredScope =
            PermissionPolicies.ToDuendeScope(permission);

        var grantedScopes = user.Claims
            .Where(claim =>
                claim.Type == "scope" ||
                claim.Type == "scp")
            .SelectMany(claim =>
                claim.Value.Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries |
                    StringSplitOptions.TrimEntries));

        if (grantedScopes.Contains(
                requiredScope,
                StringComparer.Ordinal))
        {
            return true;
        }

        // Backward compatibility with the original broad write scopes.
        if (permission is PermissionPolicies.AppointmentsCreate
            or PermissionPolicies.AppointmentsUpdate)
        {
            return grantedScopes.Contains(
                "appointments.write",
                StringComparer.Ordinal);
        }

        if (permission is PermissionPolicies.CatalogCreate
            or PermissionPolicies.CatalogUpdate)
        {
            return grantedScopes.Contains(
                "catalog.write",
                StringComparer.Ordinal);
        }

        return false;
    }
}
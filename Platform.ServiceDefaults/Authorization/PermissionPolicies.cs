using Microsoft.AspNetCore.Authorization;

namespace Platform.ServiceDefaults.Authorization;

public static class PermissionPolicies
{
    public const string AppointmentsRead = "appointments:read";
    public const string AppointmentsCreate = "appointments:create";
    public const string AppointmentsUpdate = "appointments:update";
    public const string AppointmentsDelete = "appointments:delete";
    public const string AppointmentsApprove = "appointments:approve";

    public const string CatalogRead = "catalog:read";
    public const string CatalogCreate = "catalog:create";
    public const string CatalogUpdate = "catalog:update";
    public const string CatalogDelete = "catalog:delete";
    public const string CatalogPublish = "catalog:publish";

    public const string PaymentsRead = "payments:read";
    public const string PaymentsProcess = "payments:process";
    public const string PaymentsRefund = "payments:refund";

    private static readonly IReadOnlyDictionary<
        string,
        string[]> AllowedRoles =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            // Appointments.
            [AppointmentsRead] =
                ["admin", "manager", "user"],

            [AppointmentsCreate] =
                ["admin", "user"],

            [AppointmentsUpdate] =
                ["admin", "manager"],

            [AppointmentsDelete] =
                ["admin"],

            [AppointmentsApprove] =
                ["admin", "manager"],

            // Catalog.
            [CatalogRead] =
                ["admin", "manager", "user", "guest"],

            [CatalogCreate] =
                ["admin"],

            [CatalogUpdate] =
                ["admin", "manager"],

            [CatalogDelete] =
                ["admin"],

            [CatalogPublish] =
                ["admin", "manager"],

            // Payments.
            [PaymentsRead] =
                ["admin"],

            [PaymentsProcess] =
                ["admin"],

            [PaymentsRefund] =
                ["admin"]
        };

    public static IEnumerable<string> All =>
        AllowedRoles.Keys;

    public static string GetPolicyName(string permission)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);

        if (!AllowedRoles.ContainsKey(permission))
        {
            throw new ArgumentException(
                $"Unknown platform permission: {permission}",
                nameof(permission));
        }

        return $"permission:{permission}";
    }

    public static IReadOnlyCollection<string> GetAllowedRoles(
        string permission)
    {
        if (!AllowedRoles.TryGetValue(permission, out var roles))
        {
            throw new ArgumentException(
                $"Unknown platform permission: {permission}",
                nameof(permission));
        }

        return roles;
    }

    public static string ToDuendeScope(string permission)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);

        return permission.Replace(':', '.');
    }

    public static void AddPolicies(
        AuthorizationOptions options)
    {
        foreach (var permission in All)
        {
            options.AddPolicy(
                GetPolicyName(permission),
                policy =>
                {
                    policy.RequireAuthenticatedUser();

                    policy.AddRequirements(
                        new PermissionRequirement(permission));
                });
        }
    }
}
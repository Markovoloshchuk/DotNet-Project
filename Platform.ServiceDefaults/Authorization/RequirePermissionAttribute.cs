
using Microsoft.AspNetCore.Authorization;

namespace Platform.ServiceDefaults.Authorization;

[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Method,
    AllowMultiple = false,
    Inherited = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    public RequirePermissionAttribute(string permission)
    {
        Policy = PermissionPolicies.GetPolicyName(permission);
    }
}

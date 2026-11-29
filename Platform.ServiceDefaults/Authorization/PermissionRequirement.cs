using Microsoft.AspNetCore.Authorization;

namespace Platform.ServiceDefaults.Authorization;

public sealed record PermissionRequirement(string Permission)
    : IAuthorizationRequirement;
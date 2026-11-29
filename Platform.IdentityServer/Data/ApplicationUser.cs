using Microsoft.AspNetCore.Identity;

namespace Platform.IdentityServer.Data;

public sealed class ApplicationUser : IdentityUser
{
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
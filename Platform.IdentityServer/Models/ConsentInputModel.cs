using System.ComponentModel.DataAnnotations;

namespace Platform.IdentityServer.Models;

public sealed class ConsentInputModel
{
    [Required]
    public string ReturnUrl { get; set; } = string.Empty;

    public bool AllowAccess { get; set; }

    public bool RememberConsent { get; set; }

    public string[] Scopes { get; set; } = [];
}
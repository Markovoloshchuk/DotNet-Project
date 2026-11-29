using System.ComponentModel.DataAnnotations;

namespace Platform.IdentityServer.Models;

public sealed class LoginViewModel
{
    [Required]
    [Display(Name = "Username or email")]
    public string UserName { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Remember me")]
    public bool RememberLogin { get; set; }

    public string? ReturnUrl { get; set; }
}
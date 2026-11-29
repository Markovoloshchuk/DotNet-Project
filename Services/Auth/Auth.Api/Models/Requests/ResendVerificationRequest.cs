using System.ComponentModel.DataAnnotations;

namespace Auth.Api.Models.Requests;

public sealed class ResendVerificationRequest
{
    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; init; } = string.Empty;
}
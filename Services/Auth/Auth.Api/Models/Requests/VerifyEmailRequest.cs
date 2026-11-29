using System.ComponentModel.DataAnnotations;

namespace Auth.Api.Models.Requests;

public sealed class VerifyEmailRequest
{
    [Required]
    public string UserId { get; init; } = string.Empty;

    [Required]
    public string Token { get; init; } = string.Empty;
}
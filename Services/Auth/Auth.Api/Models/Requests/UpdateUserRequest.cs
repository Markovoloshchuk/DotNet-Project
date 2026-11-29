using System.ComponentModel.DataAnnotations;

namespace Auth.Api.Models.Requests;

public sealed class UpdateUserRequest
{
    [StringLength(50, MinimumLength = 3)]
    public string? UserName { get; init; }

    [EmailAddress]
    [StringLength(256)]
    public string? Email { get; init; }
}
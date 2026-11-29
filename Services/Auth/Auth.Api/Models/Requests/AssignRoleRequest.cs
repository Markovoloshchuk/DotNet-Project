using System.ComponentModel.DataAnnotations;

namespace Auth.Api.Models.Requests;

public sealed class AssignRoleRequest
{
    [Required]
    [StringLength(50, MinimumLength = 2)]
    public string Role { get; init; } = string.Empty;
}
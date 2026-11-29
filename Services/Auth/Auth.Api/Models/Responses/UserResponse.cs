namespace Auth.Api.Models.Responses;

public sealed record UserResponse(
    string Id,
    string? UserName,
    string? Email,
    bool EmailConfirmed,
    DateTime CreatedAt);
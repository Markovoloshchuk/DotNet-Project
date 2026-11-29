namespace Auth.Api.Models.Responses;

public sealed record RefreshTokenResponse(
    Guid Id,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc,
    DateTime? RevokedAtUtc,
    string? CreatedByIp,
    string? RevokedByIp,
    bool IsActive);
namespace Auth.Api.Models.Responses;

public sealed record AccessTokenResponse(
    string AccessToken,
    string TokenType,
    DateTime ExpiresAtUtc);
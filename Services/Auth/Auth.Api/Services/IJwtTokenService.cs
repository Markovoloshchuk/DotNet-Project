
using Auth.Api.Data;
using Auth.Api.Models;

namespace Auth.Api.Services;

public interface IJwtTokenService
{
    Task<TokenPair> CreateTokenPairAsync(
        ApplicationUser user,
        string? ipAddress = null,
        CancellationToken cancellationToken = default);

    Task<TokenPair?> RefreshTokenAsync(
        string refreshToken,
        string? ipAddress = null,
        CancellationToken cancellationToken = default);

    Task<bool> RevokeRefreshTokenAsync(
        string refreshToken,
        string? ipAddress = null,
        CancellationToken cancellationToken = default);

    Task<int> RevokeAllRefreshTokensAsync(
        string userId,
        string? ipAddress = null,
        CancellationToken cancellationToken = default);
}

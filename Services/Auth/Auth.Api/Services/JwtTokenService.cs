
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Auth.Api.Configuration;
using Auth.Api.Data;
using Auth.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Auth.Api.Services;

public sealed class JwtTokenService : IJwtTokenService
{
    private readonly AuthDbContext _dbContext;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly JwtOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly JwtSecurityTokenHandler _tokenHandler = new();

    private readonly SigningCredentials _signingCredentials;

    public JwtTokenService(
        AuthDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        IOptions<JwtOptions> options,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _options = options.Value;
        _timeProvider = timeProvider;

        var key = Encoding.UTF8.GetBytes(_options.SecretKey);

        if (key.Length < 32)
        {
            throw new InvalidOperationException(
                "JWT secret key must contain at least 32 bytes.");
        }

        _signingCredentials = new SigningCredentials(
            new SymmetricSecurityKey(key),
            SecurityAlgorithms.HmacSha256);
    }

    public async Task<TokenPair> CreateTokenPairAsync(
        ApplicationUser user,
        string? ipAddress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var roles = await _userManager.GetRolesAsync(user);

        var tokenPair = CreateTokenPair(
            user,
            roles,
            now);

        var refreshTokenEntity = CreateRefreshTokenEntity(
            user.Id,
            tokenPair.RefreshToken,
            now,
            tokenPair.RefreshTokenExpiresAtUtc,
            ipAddress);

        _dbContext.RefreshTokens.Add(refreshTokenEntity);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return tokenPair;
    }

    public async Task<TokenPair?> RefreshTokenAsync(
        string refreshToken,
        string? ipAddress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return null;
        }

        var tokenHash = HashToken(refreshToken);

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        await using var transaction =
            await _dbContext.Database.BeginTransactionAsync(
                cancellationToken);

        var storedToken = await _dbContext.RefreshTokens
            .SingleOrDefaultAsync(
                token => token.TokenHash == tokenHash,
                cancellationToken);

        if (storedToken is null)
        {
            return null;
        }

        if (!storedToken.IsActive(now))
        {
            return null;
        }

        var user = await _userManager.FindByIdAsync(
            storedToken.UserId);

        if (user is null)
        {
            return null;
        }

        // Generate the replacement token pair.
        var roles = await _userManager.GetRolesAsync(user);

        var tokenPair = CreateTokenPair(
            user,
            roles,
            now);

        var replacementHash = HashToken(
            tokenPair.RefreshToken);

        // Revoke the old refresh token.
        storedToken.Revoke(
            now,
            ipAddress,
            replacementHash);

        // Store only the hash of the new refresh token.
        var replacementToken = CreateRefreshTokenEntity(
            user.Id,
            tokenPair.RefreshToken,
            now,
            tokenPair.RefreshTokenExpiresAtUtc,
            ipAddress);

        _dbContext.RefreshTokens.Add(replacementToken);

        try
        {
            await _dbContext.SaveChangesAsync(
                cancellationToken);

            await transaction.CommitAsync(
                cancellationToken);

            return tokenPair;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request has already rotated this token.
            await transaction.RollbackAsync(
                CancellationToken.None);

            return null;
        }
    }

    public async Task<bool> RevokeRefreshTokenAsync(
        string refreshToken,
        string? ipAddress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return false;
        }

        var tokenHash = HashToken(refreshToken);

        var token = await _dbContext.RefreshTokens
            .SingleOrDefaultAsync(
                item => item.TokenHash == tokenHash,
                cancellationToken);

        if (token is null || token.RevokedAtUtc.HasValue)
        {
            return false;
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        token.Revoke(now, ipAddress);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    public async Task<int> RevokeAllRefreshTokensAsync(
        string userId,
        string? ipAddress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        var tokens = await _dbContext.RefreshTokens
            .Where(token =>
                token.UserId == userId &&
                token.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        if (tokens.Count == 0)
        {
            return 0;
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        foreach (var token in tokens)
        {
            token.Revoke(now, ipAddress);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return tokens.Count;
    }

    private TokenPair CreateTokenPair(
        ApplicationUser user,
        IList<string> roles,
        DateTime now)
    {
        var accessTokenExpiresAt = now.AddMinutes(
            _options.AccessTokenMinutes);

        var refreshTokenExpiresAt = now.AddDays(
            _options.RefreshTokenDays);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new("userId", user.Id),

            new(
                "username",
                user.UserName ?? string.Empty),

            new(
                JwtRegisteredClaimNames.Jti,
                Guid.NewGuid().ToString()),

            new(
                JwtRegisteredClaimNames.Iat,
                new DateTimeOffset(now)
                    .ToUnixTimeSeconds()
                    .ToString(
                        System.Globalization.CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64)
        };

        // Standard role claims for ASP.NET Core authorization.
        foreach (var role in roles.Distinct(
                     StringComparer.OrdinalIgnoreCase))
        {
            claims.Add(new Claim("role", role));
            claims.Add(new Claim("roles", role));
        }

        var jwt = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now,
            expires: accessTokenExpiresAt,
            signingCredentials: _signingCredentials);

        var accessToken = _tokenHandler.WriteToken(jwt);

        var refreshToken = GenerateRefreshToken();

        return new TokenPair(
            AccessToken: accessToken,
            AccessTokenExpiresAtUtc: accessTokenExpiresAt,
            RefreshToken: refreshToken,
            RefreshTokenExpiresAtUtc: refreshTokenExpiresAt);
    }

    private static RefreshToken CreateRefreshTokenEntity(
        string userId,
        string refreshToken,
        DateTime createdAtUtc,
        DateTime expiresAtUtc,
        string? ipAddress)
    {
        return new RefreshToken(
            userId: userId,
            tokenHash: HashToken(refreshToken),
            createdAtUtc: createdAtUtc,
            expiresAtUtc: expiresAtUtc,
            createdByIp: ipAddress);
    }

    private static string GenerateRefreshToken()
    {
        var randomBytes = RandomNumberGenerator.GetBytes(64);

        return WebEncoders.Base64UrlEncode(randomBytes);
    }

    private static string HashToken(string token)
    {
        var tokenBytes = Encoding.UTF8.GetBytes(token);

        var hashBytes = SHA256.HashData(tokenBytes);

        return Convert.ToHexString(hashBytes);
    }
}

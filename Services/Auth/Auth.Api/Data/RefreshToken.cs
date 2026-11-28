
namespace Auth.Api.Data;

public sealed class RefreshToken
{
    public Guid Id { get; private set; } = Guid.NewGuid();

    public string UserId { get; private set; } = string.Empty;

    // SHA-256 hash of the original refresh token.
    public string TokenHash { get; private set; } = string.Empty;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime ExpiresAtUtc { get; private set; }

    public DateTime? RevokedAtUtc { get; private set; }

    public string? CreatedByIp { get; private set; }

    public string? RevokedByIp { get; private set; }

    // Hash of the replacement token after rotation.
    public string? ReplacedByTokenHash { get; private set; }

    // SQL Server rowversion for optimistic concurrency.
    public byte[] RowVersion { get; private set; } = [];

    public bool IsActive(DateTime utcNow)
    {
        return RevokedAtUtc is null && ExpiresAtUtc > utcNow;
    }

    private RefreshToken()
    {
    }

    public RefreshToken(
        string userId,
        string tokenHash,
        DateTime createdAtUtc,
        DateTime expiresAtUtc,
        string? createdByIp = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        if (tokenHash.Length != 64)
        {
            throw new ArgumentException(
                "Token hash must contain exactly 64 hexadecimal characters.",
                nameof(tokenHash));
        }

        if (expiresAtUtc <= createdAtUtc)
        {
            throw new ArgumentException(
                "Expiration date must be later than creation date.");
        }

        UserId = userId;
        TokenHash = tokenHash;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
        CreatedByIp = createdByIp;
    }

    public void Revoke(
        DateTime revokedAtUtc,
        string? revokedByIp = null,
        string? replacedByTokenHash = null)
    {
        if (RevokedAtUtc.HasValue)
        {
            return;
        }

        if (revokedAtUtc < CreatedAtUtc)
        {
            throw new ArgumentException(
                "Revocation date cannot precede creation date.");
        }

        RevokedAtUtc = revokedAtUtc;
        RevokedByIp = revokedByIp;
        ReplacedByTokenHash = replacedByTokenHash;
    }
}

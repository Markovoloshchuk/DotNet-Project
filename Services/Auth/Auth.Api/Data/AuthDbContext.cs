
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Data;

public sealed class AuthDbContext(
    DbContextOptions<AuthDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(user => user.CreatedAt)
                .HasColumnType("datetime2")
                .HasDefaultValueSql("SYSUTCDATETIME()");
        });

        builder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("RefreshTokens");

            entity.HasKey(token => token.Id);

            entity.Property(token => token.TokenHash)
                .HasMaxLength(64)
                .IsRequired();

            entity.HasIndex(token => token.TokenHash)
                .IsUnique();

            entity.Property(token => token.UserId)
                .HasMaxLength(450)
                .IsRequired();

            entity.HasIndex(token => token.UserId);

            entity.Property(token => token.CreatedAtUtc)
                .HasColumnType("datetime2")
                .IsRequired();

            entity.Property(token => token.ExpiresAtUtc)
                .HasColumnType("datetime2")
                .IsRequired();

            entity.Property(token => token.RevokedAtUtc)
                .HasColumnType("datetime2");

            entity.Property(token => token.CreatedByIp)
                .HasMaxLength(45);

            entity.Property(token => token.RevokedByIp)
                .HasMaxLength(45);

            entity.Property(token => token.ReplacedByTokenHash)
                .HasMaxLength(64);

            entity.Property(token => token.RowVersion)
                .IsRowVersion();

            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

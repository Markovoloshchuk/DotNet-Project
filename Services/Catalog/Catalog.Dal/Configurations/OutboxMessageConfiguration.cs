using Catalog.Dal.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Catalog.Dal.Configurations;

public sealed class OutboxMessageConfiguration
    : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");

        builder.HasKey(message => message.EventId);

        builder.Property(message => message.EventId)
            .ValueGeneratedNever();

        builder.Property(message => message.EventType)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(message => message.CorrelationId)
            .HasMaxLength(128)
            .IsRequired();
        
        builder.Property(message => message.TraceParent)
            .HasMaxLength(128)
            .IsRequired(false);

        builder.Property(message => message.Payload)
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(message => message.OccurredAtUtc)
            .HasColumnType("datetime2")
            .IsRequired();

        builder.Property(message => message.ProcessedAtUtc)
            .HasColumnType("datetime2")
            .IsRequired(false);

        builder.Property(message => message.AttemptCount)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(message => message.NextAttemptAtUtc)
            .HasColumnType("datetime2")
            .IsRequired(false);

        builder.Property(message => message.LastError)
            .HasMaxLength(4000)
            .IsRequired(false);

        builder.HasIndex(message => new
            {
                message.ProcessedAtUtc,
                message.NextAttemptAtUtc,
                message.OccurredAtUtc
            })
            .HasDatabaseName("IX_OutboxMessages_Dispatch");
    }
}
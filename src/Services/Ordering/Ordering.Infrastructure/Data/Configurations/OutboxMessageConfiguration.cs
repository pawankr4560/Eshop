using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Infrastructure.Data.Entities;

namespace Ordering.Infrastructure.Data.Configurations;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id).ValueGeneratedNever();
        builder.Property(message => message.EventType).HasMaxLength(512).IsRequired();
        builder.Property(message => message.Payload).IsRequired();
        builder.Property(message => message.OccurredAtUtc).HasColumnType("datetime2").IsRequired();
        builder.Property(message => message.ProcessedAtUtc).HasColumnType("datetime2");
        builder.Property(message => message.NextAttemptAtUtc).HasColumnType("datetime2");
        builder.Property(message => message.ClaimExpiresAtUtc).HasColumnType("datetime2");
        builder.Property(message => message.LastError).HasMaxLength(4000);
        builder.Property(message => message.RetryCount).IsRequired();
        builder.Property(message => message.ClaimToken).IsConcurrencyToken();
        builder.HasIndex(message => new
        {
            message.ProcessedAtUtc,
            message.NextAttemptAtUtc,
            message.OccurredAtUtc
        }).HasDatabaseName("IX_OutboxMessages_Pending");
        builder.HasIndex(message => message.ClaimExpiresAtUtc)
            .HasDatabaseName("IX_OutboxMessages_ClaimExpiresAtUtc");
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notification.Infrastructure.Data.Entities;

namespace Notification.Infrastructure.Data.Configurations;

public sealed class ProcessedIntegrationEventConfiguration : IEntityTypeConfiguration<ProcessedIntegrationEvent>
{
    public void Configure(EntityTypeBuilder<ProcessedIntegrationEvent> builder)
    {
        builder.ToTable("ProcessedIntegrationEvents");
        builder.HasKey(receipt => receipt.EventId).HasName("PK_ProcessedIntegrationEvents");
        builder.Property(receipt => receipt.EventId).ValueGeneratedNever();
        builder.Property(receipt => receipt.ProcessedAtUtc)
            .HasColumnType("datetimeoffset(7)")
            .IsRequired();
    }
}

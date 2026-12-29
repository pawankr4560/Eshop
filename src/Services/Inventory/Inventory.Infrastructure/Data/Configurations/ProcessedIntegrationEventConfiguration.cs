using Inventory.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Data.Configurations;

public sealed class ProcessedIntegrationEventConfiguration : IEntityTypeConfiguration<ProcessedIntegrationEvent>
{
    public void Configure(EntityTypeBuilder<ProcessedIntegrationEvent> builder)
    {
        builder.ToTable("ProcessedIntegrationEvents");
        builder.HasKey(receipt => receipt.EventId)
            .HasName("PK_ProcessedIntegrationEvents");
        builder.Property(receipt => receipt.EventId)
            .ValueGeneratedNever();
        builder.Property(receipt => receipt.ProcessedAtUtc)
            .HasColumnType("datetimeoffset(7)")
            .IsRequired();
        builder.Property(receipt => receipt.ResultRoutingKey).HasMaxLength(200);
        builder.Property(receipt => receipt.ResultEventType).HasMaxLength(300);
        builder.Property(receipt => receipt.ResultPayload);
    }
}

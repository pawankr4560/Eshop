using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Infrastructure.Data.Entities;

namespace Ordering.Infrastructure.Data.Configurations;

public sealed class ProcessedSagaEventConfiguration : IEntityTypeConfiguration<ProcessedSagaEvent>
{
    public void Configure(EntityTypeBuilder<ProcessedSagaEvent> builder)
    {
        builder.ToTable("ProcessedSagaEvents");
        builder.HasKey(receipt => receipt.EventId).HasName("PK_ProcessedSagaEvents");
        builder.Property(receipt => receipt.EventId).ValueGeneratedNever();
        builder.Property(receipt => receipt.ProcessedAtUtc).HasColumnType("datetimeoffset(7)").IsRequired();
    }
}

using Inventory.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Data.Configurations;

public sealed class InventoryItemConfiguration : IEntityTypeConfiguration<InventoryItem>
{
    public void Configure(EntityTypeBuilder<InventoryItem> builder)
    {
        builder.ToTable("InventoryItems", table =>
        {
            table.HasCheckConstraint("CK_InventoryItems_ProductId_Positive", "[ProductId] > 0");
            table.HasCheckConstraint("CK_InventoryItems_Quantities_NonNegative", "[AvailableQuantity] >= 0 AND [ReservedQuantity] >= 0");
            table.HasCheckConstraint("CK_InventoryItems_Version_NonNegative", "[Version] >= 0");
        });
        builder.HasKey(item => item.ProductId);
        builder.Property(item => item.ProductId).ValueGeneratedNever();
        builder.Property(item => item.AvailableQuantity).IsRequired();
        builder.Property(item => item.ReservedQuantity).IsRequired();
        builder.Property(item => item.CreatedAtUtc).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(item => item.UpdatedAtUtc).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(item => item.Version).IsConcurrencyToken().IsRequired();
    }
}

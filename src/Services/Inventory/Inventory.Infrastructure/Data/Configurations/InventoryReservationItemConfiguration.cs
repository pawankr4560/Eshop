using Inventory.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Data.Configurations;

public sealed class InventoryReservationItemConfiguration : IEntityTypeConfiguration<InventoryReservationItem>
{
    public void Configure(EntityTypeBuilder<InventoryReservationItem> builder)
    {
        builder.ToTable("InventoryReservationItems", table =>
        {
            table.HasCheckConstraint("CK_InventoryReservationItems_ReservationId_NotEmpty", "[ReservationId] <> '00000000-0000-0000-0000-000000000000'");
            table.HasCheckConstraint("CK_InventoryReservationItems_ProductId_Positive", "[ProductId] > 0");
            table.HasCheckConstraint("CK_InventoryReservationItems_Quantity_Positive", "[Quantity] > 0");
        });
        builder.HasKey(item => new { item.ReservationId, item.ProductId });
        builder.Property(item => item.ReservationId).ValueGeneratedNever();
        builder.Property(item => item.ProductId).ValueGeneratedNever();
        builder.Property(item => item.Quantity).IsRequired();

        builder.HasOne<InventoryItem>()
            .WithMany()
            .HasForeignKey(item => item.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

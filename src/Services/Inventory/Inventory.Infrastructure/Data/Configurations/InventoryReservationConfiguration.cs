using Inventory.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Data.Configurations;

public sealed class InventoryReservationConfiguration : IEntityTypeConfiguration<InventoryReservation>
{
    public void Configure(EntityTypeBuilder<InventoryReservation> builder)
    {
        builder.ToTable("InventoryReservations", table =>
        {
            table.HasCheckConstraint("CK_InventoryReservations_Ids_NotEmpty", "[ReservationId] <> '00000000-0000-0000-0000-000000000000' AND [OrderId] <> '00000000-0000-0000-0000-000000000000'");
            table.HasCheckConstraint("CK_InventoryReservations_Status_Valid", "[Status] IN ('Reserved', 'Released')");
            table.HasCheckConstraint("CK_InventoryReservations_Version_NonNegative", "[Version] >= 0");
        });
        builder.HasKey(reservation => reservation.ReservationId);
        builder.Property(reservation => reservation.ReservationId).ValueGeneratedNever();
        builder.Property(reservation => reservation.OrderId).IsRequired();
        builder.Property(reservation => reservation.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(reservation => reservation.CreatedAtUtc).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(reservation => reservation.UpdatedAtUtc).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(reservation => reservation.Version).IsConcurrencyToken().IsRequired();

        builder.HasIndex(reservation => reservation.OrderId).IsUnique();
        builder.HasMany(reservation => reservation.Items)
            .WithOne()
            .HasForeignKey(item => item.ReservationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(reservation => reservation.Items)
            .HasField("_items")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

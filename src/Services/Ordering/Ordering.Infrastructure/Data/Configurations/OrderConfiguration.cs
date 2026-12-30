using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Domain.Entities;

namespace Ordering.Infrastructure.Data.Configurations;

public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");
        builder.HasKey(order => order.OrderId);
        builder.Property(order => order.OrderId).ValueGeneratedNever();
        builder.Property(order => order.CustomerId).HasMaxLength(450).IsRequired();
        builder.Property(order => order.Currency).HasMaxLength(3).IsRequired();
        builder.HasIndex(order => order.CustomerId);
        builder.Property(order => order.OrderDate).HasColumnType("datetime2").IsRequired();
        builder.Property(order => order.OrderStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(order => order.PaymentStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Ignore(order => order.TotalAmount);

        builder.HasMany(order => order.Items)
            .WithOne()
            .HasForeignKey("OrderId")
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(order => order.Items)
            .HasField("_items")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsOne(order => order.ShippingAddress, address =>
        {
            address.Property(value => value.FullName)
                .HasColumnName("ShippingFullName").HasMaxLength(200).IsRequired();
            address.Property(value => value.AddressLine)
                .HasColumnName("ShippingAddressLine").HasMaxLength(300).IsRequired();
            address.Property(value => value.City)
                .HasColumnName("ShippingCity").HasMaxLength(100).IsRequired();
            address.Property(value => value.State)
                .HasColumnName("ShippingState").HasMaxLength(100).IsRequired();
            address.Property(value => value.Country)
                .HasColumnName("ShippingCountry").HasMaxLength(100).IsRequired();
            address.Property(value => value.PostalCode)
                .HasColumnName("ShippingPostalCode").HasMaxLength(32).IsRequired();
        });
        builder.Navigation(order => order.ShippingAddress).IsRequired();
    }
}

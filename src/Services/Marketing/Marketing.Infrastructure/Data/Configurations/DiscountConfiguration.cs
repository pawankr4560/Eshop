using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Marketing.Domain.Entities;

namespace Marketing.Infrastructure.Data.Configurations;

public sealed class DiscountConfiguration : IEntityTypeConfiguration<Discount>
{
    public void Configure(EntityTypeBuilder<Discount> builder)
    {
        builder.ToTable("Discounts", table =>
        {
            table.HasCheckConstraint("CK_Discounts_Value", "CAST([Value] AS DECIMAL(18,2)) > 0");
            table.HasCheckConstraint("CK_Discounts_MinimumOrderAmount", "CAST([MinimumOrderAmount] AS DECIMAL(18,2)) >= 0");
            table.HasCheckConstraint("CK_Discounts_MaximumDiscountAmount", "[MaximumDiscountAmount] IS NULL OR CAST([MaximumDiscountAmount] AS DECIMAL(18,2)) > 0");
            table.HasCheckConstraint("CK_Discounts_PercentageValue", "[DiscountType] <> 'Percentage' OR CAST([Value] AS DECIMAL(18,2)) <= 100");
        });
        builder.HasKey(discount => discount.Id);
        builder.Property(discount => discount.Id).ValueGeneratedNever();
        builder.Property(discount => discount.CampaignId).IsRequired();
        builder.Property(discount => discount.DiscountType).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(discount => discount.Value).HasPrecision(18, 2).IsRequired();
        builder.Property(discount => discount.MinimumOrderAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(discount => discount.MaximumDiscountAmount).HasPrecision(18, 2);
        builder.Property(discount => discount.IsActive).IsRequired();
        builder.HasIndex(discount => discount.CampaignId);
    }
}

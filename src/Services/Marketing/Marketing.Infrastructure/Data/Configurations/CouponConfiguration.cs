using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Marketing.Domain.Entities;

namespace Marketing.Infrastructure.Data.Configurations;

public sealed class CouponConfiguration : IEntityTypeConfiguration<Coupon>
{
    private static readonly ValueConverter<DateTime, DateTime> UtcDateTimeConverter = new(
        value => DateTime.SpecifyKind(value, DateTimeKind.Unspecified),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public void Configure(EntityTypeBuilder<Coupon> builder)
    {
        builder.ToTable("Coupons", table =>
        {
            table.HasCheckConstraint("CK_Coupons_MaximumUsageCount", "[MaximumUsageCount] > 0");
            table.HasCheckConstraint("CK_Coupons_CurrentUsageCount", "[CurrentUsageCount] >= 0 AND [CurrentUsageCount] <= [MaximumUsageCount]");
        });
        builder.HasKey(coupon => coupon.Id);
        builder.Property(coupon => coupon.Id).ValueGeneratedNever();
        builder.Property(coupon => coupon.Code).HasMaxLength(50).IsRequired();
        builder.HasIndex(coupon => coupon.Code).IsUnique();
        builder.Property(coupon => coupon.CampaignId).IsRequired();
        builder.Property(coupon => coupon.ExpiryDateUtc)
            .HasConversion(UtcDateTimeConverter).HasColumnType("datetime2").IsRequired();
        builder.Property(coupon => coupon.MaximumUsageCount).IsRequired();
        builder.Property(coupon => coupon.CurrentUsageCount).IsConcurrencyToken().IsRequired();
        builder.Property(coupon => coupon.IsActive).IsRequired();
        builder.HasIndex(coupon => coupon.CampaignId);
        builder.HasOne<Campaign>()
            .WithMany()
            .HasForeignKey(coupon => coupon.CampaignId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

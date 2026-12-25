using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Marketing.Domain.Entities;

namespace Marketing.Infrastructure.Data.Configurations;

public sealed class CampaignConfiguration : IEntityTypeConfiguration<Campaign>
{
    private static readonly ValueConverter<DateTime, DateTime> UtcDateTimeConverter = new(
        value => DateTime.SpecifyKind(value, DateTimeKind.Unspecified),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public void Configure(EntityTypeBuilder<Campaign> builder)
    {
        builder.ToTable("Campaigns", table =>
        {
            table.HasCheckConstraint("CK_Campaigns_DateRange", "[EndDateUtc] > [StartDateUtc]");
        });
        builder.HasKey(campaign => campaign.Id);
        builder.Property(campaign => campaign.Id).ValueGeneratedNever();
        builder.Property(campaign => campaign.Name).HasMaxLength(200).IsRequired();
        builder.Property(campaign => campaign.Description).HasMaxLength(2000).IsRequired(false);
        builder.Property(campaign => campaign.StartDateUtc)
            .HasConversion(UtcDateTimeConverter).HasColumnType("datetime2").IsRequired();
        builder.Property(campaign => campaign.EndDateUtc)
            .HasConversion(UtcDateTimeConverter).HasColumnType("datetime2").IsRequired();
        builder.Property(campaign => campaign.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(campaign => campaign.Status);

        builder.HasMany(campaign => campaign.Discounts)
            .WithOne()
            .HasForeignKey(discount => discount.CampaignId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(campaign => campaign.Discounts)
            .HasField("_discounts")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

using Locations.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Locations.Infrastructure.Data.Configurations;

public sealed class CityConfiguration : IEntityTypeConfiguration<City>
{
    public void Configure(EntityTypeBuilder<City> builder)
    {
        builder.ToTable("Cities");
        builder.HasKey(city => city.Id);

        builder.Property(city => city.Id).ValueGeneratedNever();
        builder.Property(city => city.StateId).IsRequired();
        builder.Property(city => city.Name).IsRequired().HasMaxLength(100);
        builder.Property(city => city.IsActive).IsRequired();
        builder.Property(city => city.CreatedAtUtc).IsRequired();

        builder.HasIndex(city => new { city.StateId, city.Name }).IsUnique();
        builder.HasOne<State>()
            .WithMany()
            .HasForeignKey(city => city.StateId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

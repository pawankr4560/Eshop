using Locations.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Locations.Infrastructure.Data.Configurations;

public sealed class CountryConfiguration : IEntityTypeConfiguration<Country>
{
    public void Configure(EntityTypeBuilder<Country> builder)
    {
        builder.ToTable("Countries");
        builder.HasKey(country => country.Id);

        builder.Property(country => country.Id).ValueGeneratedNever();
        builder.Property(country => country.Name).IsRequired().HasMaxLength(100);
        builder.Property(country => country.ISO2Code).IsRequired().HasMaxLength(2);
        builder.Property(country => country.IsActive).IsRequired();
        builder.Property(country => country.CreatedAtUtc).IsRequired();

        builder.HasIndex(country => country.ISO2Code).IsUnique();
        builder.HasIndex(country => country.Name).IsUnique();
    }
}

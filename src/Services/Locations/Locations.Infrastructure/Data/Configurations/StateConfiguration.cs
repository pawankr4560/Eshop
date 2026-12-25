using Locations.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Locations.Infrastructure.Data.Configurations;

public sealed class StateConfiguration : IEntityTypeConfiguration<State>
{
    public void Configure(EntityTypeBuilder<State> builder)
    {
        builder.ToTable("States");
        builder.HasKey(state => state.Id);

        builder.Property(state => state.Id).ValueGeneratedNever();
        builder.Property(state => state.CountryId).IsRequired();
        builder.Property(state => state.Name).IsRequired().HasMaxLength(100);
        builder.Property(state => state.Code).HasMaxLength(10);
        builder.Property(state => state.IsActive).IsRequired();
        builder.Property(state => state.CreatedAtUtc).IsRequired();

        builder.HasIndex(state => new { state.CountryId, state.Name }).IsUnique();
        builder.HasOne<Country>()
            .WithMany()
            .HasForeignKey(state => state.CountryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

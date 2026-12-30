using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    private const int TokenHashMaxLength = 128;

    private static readonly ValueConverter<DateTime, DateTime> UtcDateTimeConverter = new(
        value => DateTime.SpecifyKind(value, DateTimeKind.Unspecified),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static readonly ValueConverter<DateTime?, DateTime?> NullableUtcDateTimeConverter = new(
        value => value.HasValue
            ? DateTime.SpecifyKind(value.Value, DateTimeKind.Unspecified)
            : null,
        value => value.HasValue
            ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc)
            : null);

    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.HasKey(refreshToken => refreshToken.Id);

        builder.Property(refreshToken => refreshToken.UserId)
            .IsRequired();

        builder.Property(refreshToken => refreshToken.TokenHash)
            .IsRequired()
            .HasMaxLength(TokenHashMaxLength);

        builder.HasIndex(refreshToken => refreshToken.TokenHash)
            .IsUnique();

        builder.Property(refreshToken => refreshToken.ExpiresAtUtc)
            .HasConversion(UtcDateTimeConverter)
            .HasColumnType("datetime2")
            .IsRequired();

        builder.Property(refreshToken => refreshToken.CreatedAtUtc)
            .HasConversion(UtcDateTimeConverter)
            .HasColumnType("datetime2")
            .IsRequired();

        builder.Property(refreshToken => refreshToken.RevokedAtUtc)
            .HasConversion(NullableUtcDateTimeConverter)
            .HasColumnType("datetime2")
            .IsRequired(false);

        builder.Property(refreshToken => refreshToken.ReplacedByTokenHash)
            .IsRequired(false)
            .HasMaxLength(TokenHashMaxLength);
    }
}

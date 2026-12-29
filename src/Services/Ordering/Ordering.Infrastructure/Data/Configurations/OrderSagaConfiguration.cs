using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Domain.Entities;

namespace Ordering.Infrastructure.Data.Configurations;

public sealed class OrderSagaConfiguration : IEntityTypeConfiguration<OrderSaga>
{
    public void Configure(EntityTypeBuilder<OrderSaga> builder)
    {
        builder.ToTable("OrderSagas");
        builder.HasKey(saga => saga.SagaId);
        builder.Property(saga => saga.SagaId).ValueGeneratedNever();
        builder.Property(saga => saga.OrderId).IsRequired();
        builder.HasOne<Order>()
            .WithOne()
            .HasForeignKey<OrderSaga>(saga => saga.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(saga => saga.State)
            .HasConversion<string>()
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(saga => saga.ReservationId).IsRequired();
        builder.Property(saga => saga.PaymentAttemptId).IsRequired();
        builder.Property(saga => saga.CancellationRequested).IsRequired();
        builder.Property(saga => saga.CreatedAtUtc).HasColumnType("datetimeoffset").IsRequired();
        builder.Property(saga => saga.UpdatedAtUtc).HasColumnType("datetimeoffset").IsRequired();
        builder.Property(saga => saga.LastError).HasMaxLength(4000);
        builder.Property(saga => saga.RetryCount).IsRequired();
        builder.Property(saga => saga.NextAttemptAtUtc).HasColumnType("datetimeoffset");
        builder.Property(saga => saga.RecoveryState)
            .HasConversion<string>()
            .HasMaxLength(40);
        builder.Property(saga => saga.RecoveredAtUtc).HasColumnType("datetimeoffset");
        builder.Property(saga => saga.Version).IsConcurrencyToken().IsRequired();

        builder.HasIndex(saga => saga.ReservationId).IsUnique();
        builder.HasIndex(saga => saga.PaymentAttemptId).IsUnique();
        builder.HasIndex(saga => new { saga.State, saga.NextAttemptAtUtc })
            .HasDatabaseName("IX_OrderSagas_State_NextAttemptAtUtc");
    }
}

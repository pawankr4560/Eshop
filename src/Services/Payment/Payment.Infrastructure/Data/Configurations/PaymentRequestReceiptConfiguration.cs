using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Payment.Infrastructure.Data.Entities;

namespace Payment.Infrastructure.Data.Configurations;

public sealed class PaymentRequestReceiptConfiguration : IEntityTypeConfiguration<PaymentRequestReceipt>
{
    public void Configure(EntityTypeBuilder<PaymentRequestReceipt> builder)
    {
        builder.ToTable("PaymentRequestReceipts", table =>
            table.HasCheckConstraint("CK_PaymentRequestReceipts_Amount_Positive", "[Amount] > 0"));
        builder.HasKey(receipt => receipt.EventId)
            .HasName("PK_PaymentRequestReceipts");
        builder.Property(receipt => receipt.EventId)
            .ValueGeneratedNever();
        builder.Property(receipt => receipt.OrderId)
            .IsRequired();
        builder.Property(receipt => receipt.PaymentAttemptId)
            .IsRequired();
        builder.Property(receipt => receipt.Amount)
            .HasPrecision(19, 4)
            .IsRequired();
        builder.Property(receipt => receipt.Currency)
            .HasMaxLength(3)
            .IsUnicode(false)
            .IsRequired();
        builder.Property(receipt => receipt.OccurredAtUtc)
            .HasColumnType("datetimeoffset(7)")
            .IsRequired();
        builder.Property(receipt => receipt.SchemaVersion)
            .IsRequired();
        builder.Property(receipt => receipt.ProcessingStatus)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(receipt => receipt.ResultEventType)
            .HasMaxLength(300);
        builder.Property(receipt => receipt.ResultRoutingKey)
            .HasMaxLength(200);
        builder.Property(receipt => receipt.ResultPayload);
        builder.Property(receipt => receipt.ReceivedAtUtc)
            .HasColumnType("datetimeoffset(7)")
            .IsRequired();
        builder.Property(receipt => receipt.ProcessedAtUtc)
            .HasColumnType("datetimeoffset(7)");
    }
}

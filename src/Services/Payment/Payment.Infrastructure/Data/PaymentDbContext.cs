using Microsoft.EntityFrameworkCore;
using Payment.Infrastructure.Data.Entities;

namespace Payment.Infrastructure.Data;

public sealed class PaymentDbContext(DbContextOptions<PaymentDbContext> options) : DbContext(options)
{
    public DbSet<PaymentRequestReceipt> PaymentRequestReceipts => Set<PaymentRequestReceipt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentDbContext).Assembly);
    }
}

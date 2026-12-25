using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Marketing.Infrastructure.Data;

public sealed class MarketingDbContextFactory : IDesignTimeDbContextFactory<MarketingDbContext>
{
    public MarketingDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__MarketingConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Set ConnectionStrings__MarketingConnection before running EF Core design-time commands.");
        }

        var options = new DbContextOptionsBuilder<MarketingDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new MarketingDbContext(options);
    }
}

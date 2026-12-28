using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Locations.Infrastructure.Data;

public sealed class LocationsDbContextFactory : IDesignTimeDbContextFactory<LocationsDbContext>
{
    public LocationsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__LocationsConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Set the ConnectionStrings__LocationsConnection environment variable to create the Locations DbContext.");
        }

        var options = new DbContextOptionsBuilder<LocationsDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new LocationsDbContext(options);
    }
}

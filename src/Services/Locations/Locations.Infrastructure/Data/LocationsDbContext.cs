using Locations.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Locations.Infrastructure.Data;

public sealed class LocationsDbContext(DbContextOptions<LocationsDbContext> options) : DbContext(options)
{
    public DbSet<Country> Countries => Set<Country>();

    public DbSet<State> States => Set<State>();

    public DbSet<City> Cities => Set<City>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LocationsDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}

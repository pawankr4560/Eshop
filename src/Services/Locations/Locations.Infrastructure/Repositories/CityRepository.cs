using Locations.Application.Interfaces;
using Locations.Domain.Entities;
using Locations.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Locations.Infrastructure.Repositories;

public sealed class CityRepository(LocationsDbContext dbContext) : ICityRepository
{
    public async Task<IReadOnlyCollection<City>> GetAllByStateIdAsync(
        Guid stateId,
        CancellationToken cancellationToken) =>
        await dbContext.Cities.AsNoTracking()
            .Where(city => city.StateId == stateId)
            .ToArrayAsync(cancellationToken);

    public Task<City?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Cities.AsNoTracking().SingleOrDefaultAsync(city => city.Id == id, cancellationToken);

    public async Task AddAsync(City city, CancellationToken cancellationToken)
    {
        await dbContext.Cities.AddAsync(city, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(City city, CancellationToken cancellationToken)
    {
        dbContext.Cities.Update(city);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

using Locations.Application.Interfaces;
using Locations.Domain.Entities;
using Locations.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Locations.Infrastructure.Repositories;

public sealed class CountryRepository(LocationsDbContext dbContext) : ICountryRepository
{
    public async Task<IReadOnlyCollection<Country>> GetAllAsync(CancellationToken cancellationToken) =>
        await dbContext.Countries.AsNoTracking().ToArrayAsync(cancellationToken);

    public Task<Country?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Countries.AsNoTracking().SingleOrDefaultAsync(country => country.Id == id, cancellationToken);

    public Task<Country?> GetByIso2CodeAsync(string iso2Code, CancellationToken cancellationToken) =>
        dbContext.Countries.AsNoTracking()
            .SingleOrDefaultAsync(country => country.ISO2Code == iso2Code, cancellationToken);

    public async Task AddAsync(Country country, CancellationToken cancellationToken)
    {
        await dbContext.Countries.AddAsync(country, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Country country, CancellationToken cancellationToken)
    {
        dbContext.Countries.Update(country);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

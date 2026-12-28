using Locations.Application.Interfaces;
using Locations.Domain.Entities;
using Locations.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Locations.Infrastructure.Repositories;

public sealed class StateRepository(LocationsDbContext dbContext) : IStateRepository
{
    public async Task<IReadOnlyCollection<State>> GetAllByCountryIdAsync(
        Guid countryId,
        CancellationToken cancellationToken) =>
        await dbContext.States.AsNoTracking()
            .Where(state => state.CountryId == countryId)
            .ToArrayAsync(cancellationToken);

    public Task<State?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.States.AsNoTracking().SingleOrDefaultAsync(state => state.Id == id, cancellationToken);

    public async Task AddAsync(State state, CancellationToken cancellationToken)
    {
        await dbContext.States.AddAsync(state, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(State state, CancellationToken cancellationToken)
    {
        dbContext.States.Update(state);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

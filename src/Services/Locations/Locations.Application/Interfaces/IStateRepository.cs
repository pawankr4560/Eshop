using Locations.Domain.Entities;

namespace Locations.Application.Interfaces;

public interface IStateRepository
{
    Task<IReadOnlyCollection<State>> GetAllByCountryIdAsync(Guid countryId, CancellationToken cancellationToken);

    Task<State?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(State state, CancellationToken cancellationToken);

    Task UpdateAsync(State state, CancellationToken cancellationToken);
}

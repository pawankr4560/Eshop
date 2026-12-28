using Locations.Domain.Entities;

namespace Locations.Application.Interfaces;

public interface ICityRepository
{
    Task<IReadOnlyCollection<City>> GetAllByStateIdAsync(Guid stateId, CancellationToken cancellationToken);

    Task<City?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(City city, CancellationToken cancellationToken);

    Task UpdateAsync(City city, CancellationToken cancellationToken);
}

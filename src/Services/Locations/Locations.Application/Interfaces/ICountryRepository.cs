using Locations.Domain.Entities;

namespace Locations.Application.Interfaces;

public interface ICountryRepository
{
    Task<IReadOnlyCollection<Country>> GetAllAsync(CancellationToken cancellationToken);

    Task<Country?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Country?> GetByIso2CodeAsync(string iso2Code, CancellationToken cancellationToken);

    Task AddAsync(Country country, CancellationToken cancellationToken);

    Task UpdateAsync(Country country, CancellationToken cancellationToken);
}

using Locations.Application.DTOs;

namespace Locations.Application.Services;

public interface ILocationsService
{
    Task<IReadOnlyCollection<CountryResponse>> GetActiveCountriesAsync(CancellationToken cancellationToken);

    Task<CountryResponse> GetCountryByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<StateResponse>> GetActiveStatesByCountryIdAsync(Guid countryId, CancellationToken cancellationToken);

    Task<StateResponse> GetStateByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<CityResponse>> GetActiveCitiesByStateIdAsync(Guid stateId, CancellationToken cancellationToken);

    Task<CityResponse> GetCityByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<CountryResponse> CreateCountryAsync(CreateCountryRequest request, CancellationToken cancellationToken);

    Task<StateResponse> CreateStateAsync(CreateStateRequest request, CancellationToken cancellationToken);

    Task<CityResponse> CreateCityAsync(CreateCityRequest request, CancellationToken cancellationToken);

    Task<CountryResponse> ActivateCountryAsync(Guid id, CancellationToken cancellationToken);

    Task<CountryResponse> DeactivateCountryAsync(Guid id, CancellationToken cancellationToken);

    Task<StateResponse> ActivateStateAsync(Guid id, CancellationToken cancellationToken);

    Task<StateResponse> DeactivateStateAsync(Guid id, CancellationToken cancellationToken);

    Task<CityResponse> ActivateCityAsync(Guid id, CancellationToken cancellationToken);

    Task<CityResponse> DeactivateCityAsync(Guid id, CancellationToken cancellationToken);
}

using Locations.Application.DTOs;
using Locations.Application.Exceptions;
using Locations.Application.Interfaces;
using Locations.Domain.Entities;

namespace Locations.Application.Services;

public sealed class LocationsService : ILocationsService
{
    private readonly ICountryRepository _countryRepository;
    private readonly IStateRepository _stateRepository;
    private readonly ICityRepository _cityRepository;

    public LocationsService(
        ICountryRepository countryRepository,
        IStateRepository stateRepository,
        ICityRepository cityRepository)
    {
        _countryRepository = countryRepository;
        _stateRepository = stateRepository;
        _cityRepository = cityRepository;
    }

    public async Task<IReadOnlyCollection<CountryResponse>> GetActiveCountriesAsync(CancellationToken cancellationToken)
    {
        var countries = await _countryRepository.GetAllAsync(cancellationToken);
        return countries.Where(country => country.IsActive).Select(MapCountry).ToArray();
    }

    public async Task<CountryResponse> GetCountryByIdAsync(Guid id, CancellationToken cancellationToken) =>
        MapCountry(await GetCountryAsync(id, cancellationToken));

    public async Task<IReadOnlyCollection<StateResponse>> GetActiveStatesByCountryIdAsync(
        Guid countryId,
        CancellationToken cancellationToken)
    {
        _ = await GetCountryAsync(countryId, cancellationToken);
        var states = await _stateRepository.GetAllByCountryIdAsync(countryId, cancellationToken);
        return states.Where(state => state.IsActive).Select(MapState).ToArray();
    }

    public async Task<StateResponse> GetStateByIdAsync(Guid id, CancellationToken cancellationToken) =>
        MapState(await GetStateAsync(id, cancellationToken));

    public async Task<IReadOnlyCollection<CityResponse>> GetActiveCitiesByStateIdAsync(
        Guid stateId,
        CancellationToken cancellationToken)
    {
        _ = await GetStateAsync(stateId, cancellationToken);
        var cities = await _cityRepository.GetAllByStateIdAsync(stateId, cancellationToken);
        return cities.Where(city => city.IsActive).Select(MapCity).ToArray();
    }

    public async Task<CityResponse> GetCityByIdAsync(Guid id, CancellationToken cancellationToken) =>
        MapCity(await GetCityAsync(id, cancellationToken));

    public async Task<CountryResponse> CreateCountryAsync(
        CreateCountryRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw new LocationValidationException("Country request is required.");
        }

        Country country;
        try
        {
            country = new Country(request.Name, request.ISO2Code);
        }
        catch (ArgumentException exception)
        {
            throw new LocationValidationException(exception.Message);
        }

        if (await _countryRepository.GetByIso2CodeAsync(country.ISO2Code, cancellationToken) is not null)
        {
            throw new LocationConflictException($"A country with ISO2 code '{country.ISO2Code}' already exists.");
        }

        var existingCountries = await _countryRepository.GetAllAsync(cancellationToken);
        if (existingCountries.Any(existing =>
                string.Equals(existing.Name, country.Name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new LocationConflictException($"A country named '{country.Name}' already exists.");
        }

        await _countryRepository.AddAsync(country, cancellationToken);
        return MapCountry(country);
    }

    public async Task<StateResponse> CreateStateAsync(
        CreateStateRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw new LocationValidationException("State request is required.");
        }

        var country = await GetCountryAsync(request.CountryId, cancellationToken);
        if (!country.IsActive)
        {
            throw new LocationConflictException("A state cannot be created under an inactive country.");
        }

        var requestedName = request.Name;
        if (string.IsNullOrWhiteSpace(requestedName))
        {
            throw new LocationValidationException("State name is required.");
        }

        var normalizedName = requestedName.Trim();
        var existingStates = await _stateRepository.GetAllByCountryIdAsync(request.CountryId, cancellationToken);
        if (existingStates.Any(state =>
                string.Equals(state.Name, normalizedName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new LocationConflictException($"A state named '{normalizedName}' already exists in this country.");
        }

        State state;
        try
        {
            state = new State(request.CountryId, requestedName, request.Code);
        }
        catch (ArgumentException exception)
        {
            throw new LocationValidationException(exception.Message);
        }

        await _stateRepository.AddAsync(state, cancellationToken);
        return MapState(state);
    }

    public async Task<CityResponse> CreateCityAsync(
        CreateCityRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw new LocationValidationException("City request is required.");
        }

        var state = await GetStateAsync(request.StateId, cancellationToken);
        if (!state.IsActive)
        {
            throw new LocationConflictException("A city cannot be created under an inactive state.");
        }

        var country = await GetCountryAsync(state.CountryId, cancellationToken);
        if (!country.IsActive)
        {
            throw new LocationConflictException("A city cannot be created under an inactive country.");
        }

        var requestedName = request.Name;
        if (string.IsNullOrWhiteSpace(requestedName))
        {
            throw new LocationValidationException("City name is required.");
        }

        var normalizedName = requestedName.Trim();
        var existingCities = await _cityRepository.GetAllByStateIdAsync(request.StateId, cancellationToken);
        if (existingCities.Any(city =>
                string.Equals(city.Name, normalizedName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new LocationConflictException($"A city named '{normalizedName}' already exists in this state.");
        }

        City city;
        try
        {
            city = new City(request.StateId, requestedName);
        }
        catch (ArgumentException exception)
        {
            throw new LocationValidationException(exception.Message);
        }

        await _cityRepository.AddAsync(city, cancellationToken);
        return MapCity(city);
    }

    public Task<CountryResponse> ActivateCountryAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeCountryStatusAsync(id, activate: true, cancellationToken);

    public Task<CountryResponse> DeactivateCountryAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeCountryStatusAsync(id, activate: false, cancellationToken);

    public Task<StateResponse> ActivateStateAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeStateStatusAsync(id, activate: true, cancellationToken);

    public Task<StateResponse> DeactivateStateAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeStateStatusAsync(id, activate: false, cancellationToken);

    public Task<CityResponse> ActivateCityAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeCityStatusAsync(id, activate: true, cancellationToken);

    public Task<CityResponse> DeactivateCityAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeCityStatusAsync(id, activate: false, cancellationToken);

    private async Task<CountryResponse> ChangeCountryStatusAsync(
        Guid id,
        bool activate,
        CancellationToken cancellationToken)
    {
        var country = await GetCountryAsync(id, cancellationToken);
        try
        {
            if (activate)
            {
                country.Activate();
            }
            else
            {
                country.Deactivate();
            }
        }
        catch (InvalidOperationException exception)
        {
            throw new LocationConflictException(exception.Message);
        }

        await _countryRepository.UpdateAsync(country, cancellationToken);
        return MapCountry(country);
    }

    private async Task<StateResponse> ChangeStateStatusAsync(
        Guid id,
        bool activate,
        CancellationToken cancellationToken)
    {
        var state = await GetStateAsync(id, cancellationToken);
        try
        {
            if (activate)
            {
                state.Activate();
            }
            else
            {
                state.Deactivate();
            }
        }
        catch (InvalidOperationException exception)
        {
            throw new LocationConflictException(exception.Message);
        }

        await _stateRepository.UpdateAsync(state, cancellationToken);
        return MapState(state);
    }

    private async Task<CityResponse> ChangeCityStatusAsync(
        Guid id,
        bool activate,
        CancellationToken cancellationToken)
    {
        var city = await GetCityAsync(id, cancellationToken);
        try
        {
            if (activate)
            {
                city.Activate();
            }
            else
            {
                city.Deactivate();
            }
        }
        catch (InvalidOperationException exception)
        {
            throw new LocationConflictException(exception.Message);
        }

        await _cityRepository.UpdateAsync(city, cancellationToken);
        return MapCity(city);
    }

    private async Task<Country> GetCountryAsync(Guid id, CancellationToken cancellationToken) =>
        await _countryRepository.GetByIdAsync(id, cancellationToken)
        ?? throw new CountryNotFoundException(id);

    private async Task<State> GetStateAsync(Guid id, CancellationToken cancellationToken) =>
        await _stateRepository.GetByIdAsync(id, cancellationToken)
        ?? throw new StateNotFoundException(id);

    private async Task<City> GetCityAsync(Guid id, CancellationToken cancellationToken) =>
        await _cityRepository.GetByIdAsync(id, cancellationToken)
        ?? throw new CityNotFoundException(id);

    private static CountryResponse MapCountry(Country country) => new()
    {
        Id = country.Id,
        Name = country.Name,
        ISO2Code = country.ISO2Code,
        IsActive = country.IsActive
    };

    private static StateResponse MapState(State state) => new()
    {
        Id = state.Id,
        CountryId = state.CountryId,
        Name = state.Name,
        Code = state.Code,
        IsActive = state.IsActive
    };

    private static CityResponse MapCity(City city) => new()
    {
        Id = city.Id,
        StateId = city.StateId,
        Name = city.Name,
        IsActive = city.IsActive
    };
}

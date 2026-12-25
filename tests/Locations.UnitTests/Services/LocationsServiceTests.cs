using Locations.Application.DTOs;
using Locations.Application.Exceptions;
using Locations.Application.Interfaces;
using Locations.Application.Services;
using Locations.Domain.Entities;
using Moq;
using Xunit;

namespace Locations.UnitTests.Services;

public sealed class LocationsServiceTests
{
    private readonly Mock<ICountryRepository> _countries = new();
    private readonly Mock<IStateRepository> _states = new();
    private readonly Mock<ICityRepository> _cities = new();

    private LocationsService CreateService() => new(_countries.Object, _states.Object, _cities.Object);

    [Fact]
    public async Task CreateCountryAsync_PersistsAndMapsCountry()
    {
        var token = new CancellationTokenSource().Token;
        Country? added = null;
        _countries.Setup(repository => repository.GetByIso2CodeAsync("IN", token)).ReturnsAsync((Country?)null);
        _countries.Setup(repository => repository.GetAllAsync(token))
            .ReturnsAsync((IReadOnlyCollection<Country>)Array.Empty<Country>());
        _countries.Setup(repository => repository.AddAsync(It.IsAny<Country>(), token))
            .Callback<Country, CancellationToken>((country, _) => added = country)
            .Returns(Task.CompletedTask);

        var result = await CreateService().CreateCountryAsync(
            new CreateCountryRequest { Name = " India ", ISO2Code = "in" }, token);

        Assert.NotNull(added);
        Assert.Equal(added.Id, result.Id);
        Assert.Equal("India", result.Name);
        Assert.Equal("IN", result.ISO2Code);
        Assert.True(result.IsActive);
        _countries.Verify(repository => repository.AddAsync(added, token), Times.Once);
    }

    [Fact]
    public async Task CreateCountryAsync_RejectsDuplicateCodeOrName()
    {
        var duplicateCode = new Country("India", "IN");
        _countries.Setup(repository => repository.GetByIso2CodeAsync("IN", It.IsAny<CancellationToken>()))
            .ReturnsAsync(duplicateCode);
        await Assert.ThrowsAsync<LocationConflictException>(() => CreateService().CreateCountryAsync(
            new CreateCountryRequest { Name = "India", ISO2Code = "IN" }, CancellationToken.None));

        _countries.Setup(repository => repository.GetByIso2CodeAsync("US", It.IsAny<CancellationToken>()))
            .ReturnsAsync((Country?)null);
        _countries.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Country>)[new Country("United States", "US")]);
        await Assert.ThrowsAsync<LocationConflictException>(() => CreateService().CreateCountryAsync(
            new CreateCountryRequest { Name = " united states ", ISO2Code = "US" }, CancellationToken.None));

        _countries.Verify(repository => repository.AddAsync(It.IsAny<Country>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateCountryAsync_MapsInvalidDomainInputToValidationException()
    {
        await Assert.ThrowsAsync<LocationValidationException>(() => CreateService().CreateCountryAsync(
            new CreateCountryRequest { Name = " ", ISO2Code = "IN" }, CancellationToken.None));
        _countries.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CreateStateAsync_RequiresExistingActiveCountryAndUniqueName()
    {
        var country = new Country("India", "IN");
        _countries.Setup(repository => repository.GetByIdAsync(country.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(country);
        _states.Setup(repository => repository.GetAllByCountryIdAsync(country.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<State>)Array.Empty<State>());
        State? added = null;
        _states.Setup(repository => repository.AddAsync(It.IsAny<State>(), It.IsAny<CancellationToken>()))
            .Callback<State, CancellationToken>((state, _) => added = state)
            .Returns(Task.CompletedTask);

        var result = await CreateService().CreateStateAsync(
            new CreateStateRequest { CountryId = country.Id, Name = " Karnataka ", Code = " KA " },
            CancellationToken.None);

        Assert.NotNull(added);
        Assert.Equal(added.Id, result.Id);
        Assert.Equal(country.Id, result.CountryId);
        Assert.Equal("Karnataka", result.Name);
        Assert.Equal("KA", result.Code);
        Assert.True(result.IsActive);
    }

    [Fact]
    public async Task CreateStateAsync_RejectsMissingInactiveParentAndDuplicateName()
    {
        var missingId = Guid.NewGuid();
        _countries.Setup(repository => repository.GetByIdAsync(missingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Country?)null);
        await Assert.ThrowsAsync<CountryNotFoundException>(() => CreateService().CreateStateAsync(
            new CreateStateRequest { CountryId = missingId, Name = "Karnataka" }, CancellationToken.None));

        var inactiveCountry = new Country("India", "IN");
        inactiveCountry.Deactivate();
        _countries.Setup(repository => repository.GetByIdAsync(inactiveCountry.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inactiveCountry);
        await Assert.ThrowsAsync<LocationConflictException>(() => CreateService().CreateStateAsync(
            new CreateStateRequest { CountryId = inactiveCountry.Id, Name = "Karnataka" }, CancellationToken.None));

        var activeCountry = new Country("United States", "US");
        var existingState = new State(activeCountry.Id, "California");
        _countries.Setup(repository => repository.GetByIdAsync(activeCountry.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeCountry);
        _states.Setup(repository => repository.GetAllByCountryIdAsync(activeCountry.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<State>)[existingState]);
        await Assert.ThrowsAsync<LocationConflictException>(() => CreateService().CreateStateAsync(
            new CreateStateRequest { CountryId = activeCountry.Id, Name = " california " }, CancellationToken.None));

        _states.Verify(repository => repository.AddAsync(It.IsAny<State>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateCityAsync_RequiresActiveStateAndCountryAndUniqueName()
    {
        var country = new Country("India", "IN");
        var state = new State(country.Id, "Karnataka");
        _states.Setup(repository => repository.GetByIdAsync(state.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(state);
        _countries.Setup(repository => repository.GetByIdAsync(country.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(country);
        _cities.Setup(repository => repository.GetAllByStateIdAsync(state.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<City>)Array.Empty<City>());
        City? added = null;
        _cities.Setup(repository => repository.AddAsync(It.IsAny<City>(), It.IsAny<CancellationToken>()))
            .Callback<City, CancellationToken>((city, _) => added = city)
            .Returns(Task.CompletedTask);

        var result = await CreateService().CreateCityAsync(
            new CreateCityRequest { StateId = state.Id, Name = " Bengaluru " }, CancellationToken.None);

        Assert.NotNull(added);
        Assert.Equal(added.Id, result.Id);
        Assert.Equal(state.Id, result.StateId);
        Assert.Equal("Bengaluru", result.Name);
        Assert.True(result.IsActive);
    }

    [Fact]
    public async Task CreateCityAsync_RejectsMissingInactiveParentsAndDuplicateName()
    {
        var missingStateId = Guid.NewGuid();
        _states.Setup(repository => repository.GetByIdAsync(missingStateId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((State?)null);
        await Assert.ThrowsAsync<StateNotFoundException>(() => CreateService().CreateCityAsync(
            new CreateCityRequest { StateId = missingStateId, Name = "Bengaluru" }, CancellationToken.None));

        var country = new Country("India", "IN");
        var inactiveState = new State(country.Id, "Karnataka");
        inactiveState.Deactivate();
        _states.Setup(repository => repository.GetByIdAsync(inactiveState.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inactiveState);
        await Assert.ThrowsAsync<LocationConflictException>(() => CreateService().CreateCityAsync(
            new CreateCityRequest { StateId = inactiveState.Id, Name = "Bengaluru" }, CancellationToken.None));

        var state = new State(country.Id, "California");
        var inactiveCountry = new Country("United States", "US");
        var stateUnderInactiveCountry = new State(inactiveCountry.Id, "Nevada");
        _states.Setup(repository => repository.GetByIdAsync(stateUnderInactiveCountry.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stateUnderInactiveCountry);
        inactiveCountry.Deactivate();
        _countries.Setup(repository => repository.GetByIdAsync(inactiveCountry.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inactiveCountry);
        await Assert.ThrowsAsync<LocationConflictException>(() => CreateService().CreateCityAsync(
            new CreateCityRequest { StateId = stateUnderInactiveCountry.Id, Name = "Reno" }, CancellationToken.None));

        var existingCity = new City(state.Id, "Los Angeles");
        _states.Setup(repository => repository.GetByIdAsync(state.Id, It.IsAny<CancellationToken>())).ReturnsAsync(state);
        _countries.Setup(repository => repository.GetByIdAsync(country.Id, It.IsAny<CancellationToken>())).ReturnsAsync(country);
        _cities.Setup(repository => repository.GetAllByStateIdAsync(state.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<City>)[existingCity]);
        await Assert.ThrowsAsync<LocationConflictException>(() => CreateService().CreateCityAsync(
            new CreateCityRequest { StateId = state.Id, Name = " los angeles " }, CancellationToken.None));

        _cities.Verify(repository => repository.AddAsync(It.IsAny<City>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetActiveCollectionMethods_FilterInactiveLocationsAndMapResults()
    {
        var activeCountry = new Country("India", "IN");
        var inactiveCountry = new Country("Japan", "JP");
        inactiveCountry.Deactivate();
        _countries.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Country>)[activeCountry, inactiveCountry]);

        var activeState = new State(activeCountry.Id, "Karnataka");
        var inactiveState = new State(activeCountry.Id, "Goa");
        inactiveState.Deactivate();
        _countries.Setup(repository => repository.GetByIdAsync(activeCountry.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeCountry);
        _states.Setup(repository => repository.GetAllByCountryIdAsync(activeCountry.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<State>)[activeState, inactiveState]);

        var activeCity = new City(activeState.Id, "Bengaluru");
        var inactiveCity = new City(activeState.Id, "Mysuru");
        inactiveCity.Deactivate();
        _states.Setup(repository => repository.GetByIdAsync(activeState.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeState);
        _cities.Setup(repository => repository.GetAllByStateIdAsync(activeState.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<City>)[activeCity, inactiveCity]);

        var service = CreateService();
        Assert.Equal(activeCountry.Id, Assert.Single(await service.GetActiveCountriesAsync(CancellationToken.None)).Id);
        Assert.Equal(activeState.Id, Assert.Single(await service.GetActiveStatesByCountryIdAsync(activeCountry.Id, CancellationToken.None)).Id);
        Assert.Equal(activeCity.Id, Assert.Single(await service.GetActiveCitiesByStateIdAsync(activeState.Id, CancellationToken.None)).Id);
    }

    [Fact]
    public async Task GetByIdMethods_ReturnMappedLocationsOrThrowNotFound()
    {
        var country = new Country("India", "IN");
        var state = new State(country.Id, "Karnataka");
        var city = new City(state.Id, "Bengaluru");
        _countries.Setup(repository => repository.GetByIdAsync(country.Id, It.IsAny<CancellationToken>())).ReturnsAsync(country);
        _states.Setup(repository => repository.GetByIdAsync(state.Id, It.IsAny<CancellationToken>())).ReturnsAsync(state);
        _cities.Setup(repository => repository.GetByIdAsync(city.Id, It.IsAny<CancellationToken>())).ReturnsAsync(city);

        var service = CreateService();
        Assert.Equal(country.Id, (await service.GetCountryByIdAsync(country.Id, CancellationToken.None)).Id);
        Assert.Equal(state.Id, (await service.GetStateByIdAsync(state.Id, CancellationToken.None)).Id);
        Assert.Equal(city.Id, (await service.GetCityByIdAsync(city.Id, CancellationToken.None)).Id);

        var missingId = Guid.NewGuid();
        _countries.Setup(repository => repository.GetByIdAsync(missingId, It.IsAny<CancellationToken>())).ReturnsAsync((Country?)null);
        _states.Setup(repository => repository.GetByIdAsync(missingId, It.IsAny<CancellationToken>())).ReturnsAsync((State?)null);
        _cities.Setup(repository => repository.GetByIdAsync(missingId, It.IsAny<CancellationToken>())).ReturnsAsync((City?)null);
        await Assert.ThrowsAsync<CountryNotFoundException>(() => service.GetCountryByIdAsync(missingId, CancellationToken.None));
        await Assert.ThrowsAsync<StateNotFoundException>(() => service.GetStateByIdAsync(missingId, CancellationToken.None));
        await Assert.ThrowsAsync<CityNotFoundException>(() => service.GetCityByIdAsync(missingId, CancellationToken.None));
    }

    [Fact]
    public async Task ChildListMethods_ThrowWhenParentDoesNotExist()
    {
        var missingId = Guid.NewGuid();
        _countries.Setup(repository => repository.GetByIdAsync(missingId, It.IsAny<CancellationToken>())).ReturnsAsync((Country?)null);
        _states.Setup(repository => repository.GetByIdAsync(missingId, It.IsAny<CancellationToken>())).ReturnsAsync((State?)null);

        await Assert.ThrowsAsync<CountryNotFoundException>(() => CreateService().GetActiveStatesByCountryIdAsync(missingId, CancellationToken.None));
        await Assert.ThrowsAsync<StateNotFoundException>(() => CreateService().GetActiveCitiesByStateIdAsync(missingId, CancellationToken.None));
    }

    [Fact]
    public async Task ActivateAndDeactivateMethods_UseDomainTransitionsAndPersistChanges()
    {
        var country = new Country("India", "IN");
        var state = new State(country.Id, "Karnataka");
        var city = new City(state.Id, "Bengaluru");
        _countries.Setup(repository => repository.GetByIdAsync(country.Id, It.IsAny<CancellationToken>())).ReturnsAsync(country);
        _states.Setup(repository => repository.GetByIdAsync(state.Id, It.IsAny<CancellationToken>())).ReturnsAsync(state);
        _cities.Setup(repository => repository.GetByIdAsync(city.Id, It.IsAny<CancellationToken>())).ReturnsAsync(city);

        var service = CreateService();
        await service.DeactivateCountryAsync(country.Id, CancellationToken.None);
        await service.ActivateCountryAsync(country.Id, CancellationToken.None);
        await service.DeactivateStateAsync(state.Id, CancellationToken.None);
        await service.ActivateStateAsync(state.Id, CancellationToken.None);
        await service.DeactivateCityAsync(city.Id, CancellationToken.None);
        await service.ActivateCityAsync(city.Id, CancellationToken.None);

        Assert.True(country.IsActive);
        Assert.True(state.IsActive);
        Assert.True(city.IsActive);
        _countries.Verify(repository => repository.UpdateAsync(country, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _states.Verify(repository => repository.UpdateAsync(state, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _cities.Verify(repository => repository.UpdateAsync(city, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task StatusMethods_TranslateInvalidTransitionsAndMissingEntities()
    {
        var country = new Country("India", "IN");
        var state = new State(country.Id, "Karnataka");
        var city = new City(state.Id, "Bengaluru");
        country.Deactivate();
        state.Deactivate();
        city.Deactivate();
        _countries.Setup(repository => repository.GetByIdAsync(country.Id, It.IsAny<CancellationToken>())).ReturnsAsync(country);
        _states.Setup(repository => repository.GetByIdAsync(state.Id, It.IsAny<CancellationToken>())).ReturnsAsync(state);
        _cities.Setup(repository => repository.GetByIdAsync(city.Id, It.IsAny<CancellationToken>())).ReturnsAsync(city);
        var service = CreateService();

        await Assert.ThrowsAsync<LocationConflictException>(() => service.DeactivateCountryAsync(country.Id, CancellationToken.None));
        await Assert.ThrowsAsync<LocationConflictException>(() => service.DeactivateStateAsync(state.Id, CancellationToken.None));
        await Assert.ThrowsAsync<LocationConflictException>(() => service.DeactivateCityAsync(city.Id, CancellationToken.None));

        await Assert.ThrowsAsync<CountryNotFoundException>(() => service.ActivateCountryAsync(Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAsync<StateNotFoundException>(() => service.ActivateStateAsync(Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAsync<CityNotFoundException>(() => service.ActivateCityAsync(Guid.NewGuid(), CancellationToken.None));
        _countries.Verify(repository => repository.UpdateAsync(It.IsAny<Country>(), It.IsAny<CancellationToken>()), Times.Never);
        _states.Verify(repository => repository.UpdateAsync(It.IsAny<State>(), It.IsAny<CancellationToken>()), Times.Never);
        _cities.Verify(repository => repository.UpdateAsync(It.IsAny<City>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Service_PropagatesCancellationTokenToRepositories()
    {
        using var source = new CancellationTokenSource();
        var token = source.Token;
        _countries.Setup(repository => repository.GetAllAsync(token))
            .ReturnsAsync((IReadOnlyCollection<Country>)Array.Empty<Country>());

        var result = await CreateService().GetActiveCountriesAsync(token);

        Assert.Empty(result);
        _countries.Verify(repository => repository.GetAllAsync(token), Times.Once);
    }
}

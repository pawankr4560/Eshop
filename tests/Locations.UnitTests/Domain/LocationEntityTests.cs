using Locations.Domain.Entities;
using Xunit;

namespace Locations.UnitTests.Domain;

public sealed class LocationEntityTests
{
    [Fact]
    public void Country_ValidCreationTrimsNameNormalizesCodeAndGeneratesUtcIdentity()
    {
        var before = DateTime.UtcNow;

        var country = new Country("  India  ", " in ");

        var after = DateTime.UtcNow;
        Assert.NotEqual(Guid.Empty, country.Id);
        Assert.Equal("India", country.Name);
        Assert.Equal("IN", country.ISO2Code);
        Assert.True(country.IsActive);
        Assert.Equal(DateTimeKind.Utc, country.CreatedAtUtc.Kind);
        Assert.InRange(country.CreatedAtUtc, before, after);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Country_RejectsEmptyName(string name) =>
        Assert.Throws<ArgumentException>(() => new Country(name, "IN"));

    [Fact]
    public void Country_RejectsNullOrTooLongName()
    {
        Assert.Throws<ArgumentNullException>(() => new Country(null!, "IN"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Country(new string('x', 101), "IN"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("USA")]
    [InlineData("1A")]
    [InlineData("éA")]
    public void Country_RejectsInvalidIso2Code(string iso2Code) =>
        Assert.Throws<ArgumentException>(() => new Country("India", iso2Code));

    [Fact]
    public void Country_ActivateAndDeactivateEnforceStateTransitions()
    {
        var country = new Country("India", "IN");
        Assert.Throws<InvalidOperationException>(country.Activate);

        country.Deactivate();
        Assert.False(country.IsActive);
        Assert.Throws<InvalidOperationException>(country.Deactivate);

        country.Activate();
        Assert.True(country.IsActive);
    }

    [Fact]
    public void State_ValidCreationTrimsFieldsAndGeneratesUtcIdentity()
    {
        var countryId = Guid.NewGuid();
        var before = DateTime.UtcNow;

        var state = new State(countryId, "  Karnataka ", " KA ");

        var after = DateTime.UtcNow;
        Assert.NotEqual(Guid.Empty, state.Id);
        Assert.Equal(countryId, state.CountryId);
        Assert.Equal("Karnataka", state.Name);
        Assert.Equal("KA", state.Code);
        Assert.True(state.IsActive);
        Assert.Equal(DateTimeKind.Utc, state.CreatedAtUtc.Kind);
        Assert.InRange(state.CreatedAtUtc, before, after);
    }

    [Fact]
    public void State_AllowsMissingCodeAndRejectsInvalidParentOrFields()
    {
        Assert.Null(new State(Guid.NewGuid(), "Karnataka").Code);
        Assert.Throws<ArgumentException>(() => new State(Guid.Empty, "Karnataka"));
        Assert.Throws<ArgumentException>(() => new State(Guid.NewGuid(), " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => new State(Guid.NewGuid(), new string('x', 101)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new State(Guid.NewGuid(), "Karnataka", new string('x', 11)));
    }

    [Fact]
    public void State_ActivateAndDeactivateEnforceStateTransitions()
    {
        var state = new State(Guid.NewGuid(), "Karnataka");
        Assert.Throws<InvalidOperationException>(state.Activate);

        state.Deactivate();
        Assert.False(state.IsActive);
        Assert.Throws<InvalidOperationException>(state.Deactivate);

        state.Activate();
        Assert.True(state.IsActive);
    }

    [Fact]
    public void City_ValidCreationTrimsNameAndGeneratesUtcIdentity()
    {
        var stateId = Guid.NewGuid();
        var before = DateTime.UtcNow;

        var city = new City(stateId, "  Bengaluru  ");

        var after = DateTime.UtcNow;
        Assert.NotEqual(Guid.Empty, city.Id);
        Assert.Equal(stateId, city.StateId);
        Assert.Equal("Bengaluru", city.Name);
        Assert.True(city.IsActive);
        Assert.Equal(DateTimeKind.Utc, city.CreatedAtUtc.Kind);
        Assert.InRange(city.CreatedAtUtc, before, after);
    }

    [Fact]
    public void City_RejectsInvalidParentAndName()
    {
        Assert.Throws<ArgumentException>(() => new City(Guid.Empty, "Bengaluru"));
        Assert.Throws<ArgumentException>(() => new City(Guid.NewGuid(), " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => new City(Guid.NewGuid(), new string('x', 101)));
    }

    [Fact]
    public void City_ActivateAndDeactivateEnforceStateTransitions()
    {
        var city = new City(Guid.NewGuid(), "Bengaluru");
        Assert.Throws<InvalidOperationException>(city.Activate);

        city.Deactivate();
        Assert.False(city.IsActive);
        Assert.Throws<InvalidOperationException>(city.Deactivate);

        city.Activate();
        Assert.True(city.IsActive);
    }
}

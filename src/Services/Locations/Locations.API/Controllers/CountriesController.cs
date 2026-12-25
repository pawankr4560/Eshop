using Locations.Application.DTOs;
using Locations.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Locations.API.Controllers;

[ApiController]
[Route("api/locations/countries")]
public sealed class CountriesController(ILocationsService locationsService) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyCollection<CountryResponse>>> GetAll(CancellationToken cancellationToken) =>
        Ok(await locationsService.GetActiveCountriesAsync(cancellationToken));

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<CountryResponse>> GetById(Guid id, CancellationToken cancellationToken) =>
        Ok(await locationsService.GetCountryByIdAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CountryResponse>> Create(
        [FromBody] CreateCountryRequest request,
        CancellationToken cancellationToken)
    {
        var country = await locationsService.CreateCountryAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = country.Id }, country);
    }

    [HttpPut("{id:guid}/activate")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CountryResponse>> Activate(Guid id, CancellationToken cancellationToken) =>
        Ok(await locationsService.ActivateCountryAsync(id, cancellationToken));

    [HttpPut("{id:guid}/deactivate")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CountryResponse>> Deactivate(Guid id, CancellationToken cancellationToken) =>
        Ok(await locationsService.DeactivateCountryAsync(id, cancellationToken));
}

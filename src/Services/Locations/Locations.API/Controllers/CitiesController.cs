using Locations.Application.DTOs;
using Locations.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Locations.API.Controllers;

[ApiController]
[Route("api/locations")]
public sealed class CitiesController(ILocationsService locationsService) : ControllerBase
{
    [HttpGet("states/{stateId:guid}/cities")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyCollection<CityResponse>>> GetByState(
        Guid stateId,
        CancellationToken cancellationToken) =>
        Ok(await locationsService.GetActiveCitiesByStateIdAsync(stateId, cancellationToken));

    [HttpGet("cities/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<CityResponse>> GetById(Guid id, CancellationToken cancellationToken) =>
        Ok(await locationsService.GetCityByIdAsync(id, cancellationToken));

    [HttpPost("cities")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CityResponse>> Create(
        [FromBody] CreateCityRequest request,
        CancellationToken cancellationToken)
    {
        var city = await locationsService.CreateCityAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = city.Id }, city);
    }

    [HttpPut("cities/{id:guid}/activate")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CityResponse>> Activate(Guid id, CancellationToken cancellationToken) =>
        Ok(await locationsService.ActivateCityAsync(id, cancellationToken));

    [HttpPut("cities/{id:guid}/deactivate")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CityResponse>> Deactivate(Guid id, CancellationToken cancellationToken) =>
        Ok(await locationsService.DeactivateCityAsync(id, cancellationToken));
}

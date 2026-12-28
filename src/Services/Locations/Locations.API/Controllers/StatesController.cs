using Locations.Application.DTOs;
using Locations.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Locations.API.Controllers;

[ApiController]
[Route("api/locations")]
public sealed class StatesController(ILocationsService locationsService) : ControllerBase
{
    [HttpGet("countries/{countryId:guid}/states")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyCollection<StateResponse>>> GetByCountry(
        Guid countryId,
        CancellationToken cancellationToken) =>
        Ok(await locationsService.GetActiveStatesByCountryIdAsync(countryId, cancellationToken));

    [HttpGet("states/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<StateResponse>> GetById(Guid id, CancellationToken cancellationToken) =>
        Ok(await locationsService.GetStateByIdAsync(id, cancellationToken));

    [HttpPost("states")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<StateResponse>> Create(
        [FromBody] CreateStateRequest request,
        CancellationToken cancellationToken)
    {
        var state = await locationsService.CreateStateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = state.Id }, state);
    }

    [HttpPut("states/{id:guid}/activate")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<StateResponse>> Activate(Guid id, CancellationToken cancellationToken) =>
        Ok(await locationsService.ActivateStateAsync(id, cancellationToken));

    [HttpPut("states/{id:guid}/deactivate")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<StateResponse>> Deactivate(Guid id, CancellationToken cancellationToken) =>
        Ok(await locationsService.DeactivateStateAsync(id, cancellationToken));
}

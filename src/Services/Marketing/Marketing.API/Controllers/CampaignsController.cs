using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Marketing.Application.DTOs;
using Marketing.Application.Services;

namespace Marketing.API.Controllers;

[ApiController]
[Route("api/marketing/campaigns")]
public sealed class CampaignsController : ControllerBase
{
    private readonly IMarketingService _marketingService;

    public CampaignsController(IMarketingService marketingService)
    {
        _marketingService = marketingService;
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CampaignResponse>> Create(
        [FromBody] CreateCampaignRequest request,
        CancellationToken cancellationToken)
    {
        var campaign = await _marketingService.CreateCampaignAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = campaign.Id }, campaign);
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyCollection<CampaignResponse>>> GetAll(CancellationToken cancellationToken)
    {
        return Ok(await _marketingService.GetCampaignsAsync(cancellationToken));
    }

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<CampaignResponse>> GetById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        return Ok(await _marketingService.GetCampaignByIdAsync(id, cancellationToken));
    }

    [HttpPut("{id:guid}/activate")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CampaignResponse>> Activate(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        return Ok(await _marketingService.ActivateCampaignAsync(id, cancellationToken));
    }

    [HttpPut("{id:guid}/deactivate")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CampaignResponse>> Deactivate(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        return Ok(await _marketingService.DeactivateCampaignAsync(id, cancellationToken));
    }
}

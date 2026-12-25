using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Marketing.Application.DTOs;
using Marketing.Application.Services;

namespace Marketing.API.Controllers;

[ApiController]
[Route("api/marketing/coupons")]
public sealed class CouponsController : ControllerBase
{
    private readonly IMarketingService _marketingService;

    public CouponsController(IMarketingService marketingService)
    {
        _marketingService = marketingService;
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CouponPublicResponse>> Create(
        [FromBody] CreateCouponRequest request,
        CancellationToken cancellationToken)
    {
        var coupon = await _marketingService.CreateCouponAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetByCode), new { code = coupon.Code }, ToPublicResponse(coupon));
    }

    [HttpGet("{code}")]
    [AllowAnonymous]
    public async Task<ActionResult<CouponPublicResponse>> GetByCode(
        [FromRoute] string code,
        CancellationToken cancellationToken)
    {
        var coupon = await _marketingService.GetCouponByCodeAsync(code, cancellationToken);
        return Ok(ToPublicResponse(coupon));
    }

    [HttpPost("apply")]
    [Authorize]
    public async Task<ActionResult<ApplyCouponResponse>> Apply(
        [FromBody] ApplyCouponRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await _marketingService.ApplyCouponAsync(request, cancellationToken));
    }

    private static CouponPublicResponse ToPublicResponse(CouponResponse coupon) => new()
    {
        Id = coupon.Id,
        Code = coupon.Code,
        CampaignId = coupon.CampaignId,
        ExpiryDateUtc = coupon.ExpiryDateUtc,
        IsActive = coupon.IsActive
    };
}

public sealed class CouponPublicResponse
{
    public Guid Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public Guid CampaignId { get; init; }

    public DateTime ExpiryDateUtc { get; init; }

    public bool IsActive { get; init; }
}

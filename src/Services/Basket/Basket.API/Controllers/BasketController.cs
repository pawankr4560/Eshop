using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Basket.Application.DTOs;
using Basket.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Basket.API.Controllers;

[ApiController]
[Authorize]
[Route("api/basket")]
public sealed class BasketController : ControllerBase
{
    private readonly IBasketService _basketService;

    public BasketController(IBasketService basketService)
    {
        _basketService = basketService;
    }

    [HttpGet]
    public async Task<ActionResult<BasketResponse>> GetBasket()
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return CustomerIdentityProblem();
        }

        return Ok(await _basketService.GetBasketAsync(customerId, HttpContext.RequestAborted));
    }

    [HttpPost("items")]
    public async Task<ActionResult<BasketResponse>> AddItem([FromBody] AddBasketItemRequest request)
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return CustomerIdentityProblem();
        }

        return Ok(await _basketService.AddItemAsync(customerId, request, HttpContext.RequestAborted));
    }

    [HttpPut("items/{productId:int}")]
    public async Task<ActionResult<BasketResponse>> UpdateItemQuantity(
        [FromRoute, Range(1, int.MaxValue)] int productId,
        [FromBody] UpdateBasketItemRequest request)
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return CustomerIdentityProblem();
        }

        return Ok(await _basketService.UpdateItemQuantityAsync(
            customerId,
            productId,
            request,
            HttpContext.RequestAborted));
    }

    [HttpDelete("items/{productId:int}")]
    public async Task<ActionResult<BasketResponse>> RemoveItem(
        [FromRoute, Range(1, int.MaxValue)] int productId)
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return CustomerIdentityProblem();
        }

        return Ok(await _basketService.RemoveItemAsync(customerId, productId, HttpContext.RequestAborted));
    }

    [HttpDelete]
    public async Task<IActionResult> ClearBasket()
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return CustomerIdentityProblem();
        }

        await _basketService.ClearBasketAsync(customerId, HttpContext.RequestAborted);
        return NoContent();
    }

    private bool TryGetCustomerId(out string customerId)
    {
        customerId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty;
        return !string.IsNullOrWhiteSpace(customerId);
    }

    private ObjectResult CustomerIdentityProblem()
    {
        return Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Customer identity is missing",
            detail: "The authenticated token does not contain a valid customer identifier.");
    }
}

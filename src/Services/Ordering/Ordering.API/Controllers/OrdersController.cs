using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Ordering.Application.DTOs;
using Ordering.Application.Services;

namespace Ordering.API.Controllers;

[ApiController]
[Authorize]
[Route("api/orders")]
public sealed class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;

    public OrdersController(IOrderService orderService)
    {
        _orderService = orderService;
    }

    [HttpPost]
    public async Task<ActionResult<OrderResponse>> CreateOrder([FromBody] CreateOrderRequest request)
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return CustomerIdentityProblem();
        }

        var order = await _orderService.CreateOrderAsync(customerId, request, HttpContext.RequestAborted);
        return CreatedAtAction(nameof(GetOrderById), new { id = order.OrderId }, order);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyCollection<OrderResponse>>> GetOrders()
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return CustomerIdentityProblem();
        }

        return Ok(await _orderService.GetOrdersByCustomerAsync(customerId, HttpContext.RequestAborted));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrderResponse>> GetOrderById([FromRoute] Guid id)
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return CustomerIdentityProblem();
        }

        return Ok(await _orderService.GetOrderByIdAsync(customerId, id, HttpContext.RequestAborted));
    }

    [HttpPut("{id:guid}/cancel")]
    public async Task<ActionResult<OrderResponse>> CancelOrder([FromRoute] Guid id)
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return CustomerIdentityProblem();
        }

        return Ok(await _orderService.CancelOrderAsync(customerId, id, HttpContext.RequestAborted));
    }

    private bool TryGetCustomerId(out string customerId)
    {
        customerId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty;
        return !string.IsNullOrWhiteSpace(customerId);
    }

    private ObjectResult CustomerIdentityProblem() => Problem(
        statusCode: StatusCodes.Status401Unauthorized,
        title: "Customer identity is missing",
        detail: "The authenticated token does not contain a valid customer identifier.");
}

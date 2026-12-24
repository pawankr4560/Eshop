using Identity.Application.DTOs;
using Identity.Application.Exceptions;
using Identity.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace Identity.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthenticationService _authenticationService;

    public AuthController(IAuthenticationService authenticationService)
    {
        _authenticationService = authenticationService;
    }

    [HttpPost("register")]
    public Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        return ExecuteAsync(async () =>
        {
            var response = await _authenticationService.RegisterAsync(
                request,
                HttpContext.RequestAborted);
            return Ok(response);
        });
    }

    [HttpPost("login")]
    public Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        return ExecuteAsync(async () =>
        {
            var response = await _authenticationService.LoginAsync(
                request,
                HttpContext.RequestAborted);
            return Ok(response);
        });
    }

    [HttpPost("refresh")]
    public Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request)
    {
        return ExecuteAsync(async () =>
        {
            var response = await _authenticationService.RefreshAsync(
                request,
                HttpContext.RequestAborted);
            return Ok(response);
        });
    }

    [HttpPost("logout")]
    public Task<IActionResult> Logout([FromBody] RefreshTokenRequest request)
    {
        return ExecuteAsync(async () =>
        {
            await _authenticationService.RevokeRefreshTokenAsync(
                request,
                HttpContext.RequestAborted);
            return NoContent();
        });
    }

    private async Task<IActionResult> ExecuteAsync(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (AccountConflictException)
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Account conflict",
                detail: "An account with the supplied email already exists.");
        }
        catch (AuthenticationException)
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Authentication failed",
                detail: "The supplied credentials or refresh token are invalid.");
        }
    }
}

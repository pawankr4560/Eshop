using System.Text.Json;
using Basket.Application.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace Basket.API.Middleware;

public sealed class ApiExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ApiExceptionMiddleware> _logger;

    public ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            _logger.LogError(
                "Basket API request failed with exception type {ExceptionType}.",
                exception.GetType().FullName);

            var (statusCode, title, detail) = exception switch
            {
                ProductNotFoundException =>
                    (StatusCodes.Status404NotFound, "Product not found", "The requested product does not exist."),
                ProductUnavailableException =>
                    (StatusCodes.Status400BadRequest, "Product unavailable", "The requested product is unavailable."),
                KeyNotFoundException =>
                    (StatusCodes.Status404NotFound, "Basket item not found", "The requested item is not in the basket."),
                ArgumentException =>
                    (StatusCodes.Status400BadRequest, "Invalid request", "The request contains invalid data."),
                _ =>
                    (StatusCodes.Status500InternalServerError, "Unexpected error", "An unexpected error occurred.")
            };

            context.Response.Clear();
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/problem+json";
            var problem = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = detail,
                Instance = context.Request.Path
            };
            await context.Response.WriteAsync(
                JsonSerializer.Serialize(problem),
                context.RequestAborted);
        }
    }
}

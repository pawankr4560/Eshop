using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Ordering.Application.Exceptions;

namespace Ordering.API.Middleware;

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
            var (statusCode, title, detail) = exception switch
            {
                OrderNotFoundException =>
                    (StatusCodes.Status404NotFound, "Order not found", "The requested order does not exist."),
                ProductNotFoundException =>
                    (StatusCodes.Status404NotFound, "Product not found", "A requested product does not exist."),
                InsufficientStockException =>
                    (StatusCodes.Status400BadRequest, "Insufficient stock", "A requested product does not have enough stock."),
                OrderValidationException or ArgumentException =>
                    (StatusCodes.Status400BadRequest, "Invalid order", "The order request is invalid or the order cannot be changed in its current state."),
                _ =>
                    (StatusCodes.Status500InternalServerError, "Unexpected error", "An unexpected error occurred.")
            };

            if (statusCode == StatusCodes.Status500InternalServerError)
            {
                _logger.LogError(
                    exception,
                    "Ordering API request failed. Method: {RequestMethod}; Path: {RequestPath}; CorrelationId: {CorrelationId}.",
                    context.Request.Method,
                    context.Request.Path,
                    context.TraceIdentifier);
            }
            else
            {
                _logger.LogInformation(
                    "Ordering API request returned {StatusCode} for {RequestPath}.",
                    statusCode,
                    context.Request.Path);
            }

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

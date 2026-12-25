using System.Text.Json;
using Locations.Application.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace Locations.API.Middleware;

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
                CountryNotFoundException =>
                    (StatusCodes.Status404NotFound, "Country not found", "The requested country does not exist."),
                StateNotFoundException =>
                    (StatusCodes.Status404NotFound, "State not found", "The requested state does not exist."),
                CityNotFoundException =>
                    (StatusCodes.Status404NotFound, "City not found", "The requested city does not exist."),
                LocationConflictException =>
                    (StatusCodes.Status409Conflict, "Location conflict", "The operation conflicts with an existing location."),
                LocationValidationException or ArgumentException =>
                    (StatusCodes.Status400BadRequest, "Invalid request", "The request contains invalid data."),
                _ =>
                    (StatusCodes.Status500InternalServerError, "Unexpected error", "An unexpected error occurred.")
            };

            if (statusCode >= StatusCodes.Status500InternalServerError)
            {
                _logger.LogError(
                    exception,
                    "Locations API request failed. Method: {RequestMethod}; Path: {RequestPath}; CorrelationId: {CorrelationId}.",
                    context.Request.Method,
                    context.Request.Path,
                    context.TraceIdentifier);
            }
            else
            {
                _logger.LogInformation(
                    "Locations API request returned {StatusCode} for {RequestPath}.",
                    statusCode,
                    context.Request.Path);
            }

            context.Response.Clear();
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = detail,
                Instance = context.Request.Path
            }), context.RequestAborted);
        }
    }
}

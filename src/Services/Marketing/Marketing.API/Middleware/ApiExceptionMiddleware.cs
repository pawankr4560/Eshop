using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Marketing.Application.Exceptions;
using Marketing.Infrastructure.Exceptions;

namespace Marketing.API.Middleware;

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
                CampaignNotFoundException =>
                    (StatusCodes.Status404NotFound, "Campaign not found", "The requested campaign does not exist."),
                CouponNotFoundException =>
                    (StatusCodes.Status404NotFound, "Coupon not found", "The requested coupon does not exist."),
                CouponNotApplicableException =>
                    (StatusCodes.Status400BadRequest, "Coupon cannot be applied", "The coupon is invalid, expired, exhausted, or does not meet the order requirements."),
                MarketingValidationException or ArgumentException =>
                    (StatusCodes.Status400BadRequest, "Invalid request", "The request contains invalid data."),
                CouponUsageConcurrencyException =>
                    (StatusCodes.Status409Conflict, "Coupon usage conflict", "The coupon changed during this request. Please retry."),
                _ =>
                    (StatusCodes.Status500InternalServerError, "Unexpected error", "An unexpected error occurred.")
            };

            if (statusCode >= StatusCodes.Status500InternalServerError)
            {
                _logger.LogError(
                    exception,
                    "Marketing API request failed. Method: {RequestMethod}; Path: {RequestPath}; CorrelationId: {CorrelationId}.",
                    context.Request.Method,
                    context.Request.Path,
                    context.TraceIdentifier);
            }
            else
            {
                _logger.LogInformation(
                    "Marketing API request returned {StatusCode} for {RequestPath}.",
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

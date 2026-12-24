
using System.Text.Json;
using System.Diagnostics;

namespace Catalog.API.Middleware;

public class ExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _logger;

    public ExceptionMiddleware(
        RequestDelegate next,
        ILogger<ExceptionMiddleware> logger)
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
        catch (Exception ex)
        {
            var activity = Activity.Current;
            var traceId = activity?.TraceId.ToString();
            var spanId = activity?.SpanId.ToString();

            // Log complete exception details
            _logger.LogError(
                ex,
                "An exception occurred while processing the request. Path: {RequestPath}. TraceId: {TraceId}. SpanId: {SpanId}. CorrelationId: {CorrelationId}",
                context.Request.Path,
                traceId,
                spanId,
                context.TraceIdentifier);

            context.Response.Clear();

            context.Response.StatusCode = ex is ArgumentException
                ? StatusCodes.Status400BadRequest
                : StatusCodes.Status500InternalServerError;

            context.Response.ContentType = "application/json";

            var response = new
            {
                statusCode = context.Response.StatusCode,
                message = ex is ArgumentException
                    ? ex.Message
                    : "An internal server error occurred."
            };

            await context.Response.WriteAsync(
                JsonSerializer.Serialize(response));
        }
    }
}

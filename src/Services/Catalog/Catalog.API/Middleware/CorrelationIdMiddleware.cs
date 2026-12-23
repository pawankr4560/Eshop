
namespace Catalog.API.Middleware;

public class CorrelationIdMiddleware
{
    private const string HeaderName = "X-Correlation-ID";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(
        RequestDelegate next,
        ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Read Correlation ID from incoming request
        var correlationId = context.Request.Headers[HeaderName]
            .FirstOrDefault();

        // Generate a new ID if missing or invalid
        if (string.IsNullOrWhiteSpace(correlationId) ||
            correlationId.Length > 100 ||
            correlationId.Any(char.IsControl))
        {
            correlationId = Guid.NewGuid().ToString("N");
        }

        // Store the ID in the current request
        context.TraceIdentifier = correlationId;

        // Return the ID in the response header
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        // Add Correlation ID to all logs within this request
        using (_logger.BeginScope(
            new Dictionary<string, object>
            {
                ["CorrelationId"] = correlationId
            }))
        {
            await _next(context);
        }
    }
}

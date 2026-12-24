using System.Diagnostics;

namespace Catalog.API.Middleware;

public class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _logger;

    public RequestLoggingMiddleware(
        RequestDelegate next,
        ILogger<RequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "An unhandled exception occurred while processing HTTP {RequestMethod} {RequestPath}.",
                context.Request.Method,
                context.Request.Path);

            throw;
        }
        finally
        {
            stopwatch.Stop();

            var activity = Activity.Current;
            var traceId = activity?.TraceId.ToString();
            var spanId = activity?.SpanId.ToString();
            var parentSpanId = activity?.ParentSpanId.ToString();

            _logger.LogInformation(
                "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {ElapsedMilliseconds:F2} ms. CorrelationId: {CorrelationId}. TraceId: {TraceId}. SpanId: {SpanId}. ParentSpanId: {ParentSpanId}",
                context.Request.Method,
                context.Request.Path,
                context.Response.StatusCode,
                stopwatch.Elapsed.TotalMilliseconds,
                context.TraceIdentifier,
                traceId,
                spanId,
                parentSpanId);
        }
    }
}

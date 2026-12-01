using System.Diagnostics;

namespace FinoboPlatform.Api.Telemetry.Logging;

/// <summary>
/// Writes one line as a request arrives and one as it completes, and for <c>/health</c> one line
/// only when it fails. See <c>docs/api/shared/telemetry/logging.md</c>.
/// </summary>
internal sealed partial class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;

    // A field rather than a captured primary-constructor parameter, because the
    // LoggerMessage source generator resolves the logger by looking for one.
    private readonly ILogger<RequestLoggingMiddleware> _logger;

    /// <summary>Wires the middleware to the next delegate and its logger.</summary>
    public RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>Logs arrival, runs the pipeline, then logs completion even on a throw.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The container probes call this several times a minute; two lines per healthy answer bury real requests.
        var isHealthProbe = HealthRoute.Matches(context.Request.Path.Value);
        if (!isHealthProbe)
        {
            LogArrival(context);
        }

        var startedAt = Stopwatch.GetTimestamp();
        try
        {
            await _next(context);
        }
        finally
        {
            // In the finally, so a request that throws is still logged with the status
            // the client was actually sent.
            if (isHealthProbe)
            {
                LogHealthFailure(context, startedAt);
            }
            else
            {
                LogCompletion(context, startedAt);
            }
        }
    }

    private void LogArrival(HttpContext context)
    {
        if (!_logger.IsEnabled(LogLevel.Information))
        {
            return;
        }

        var url = context.Request.Path + context.Request.QueryString;

        LogIncomingRequest(
            context.TraceIdentifier,
            context.Request.Method,
            url,
            context.Request.Host.Value);
    }

    private void LogCompletion(HttpContext context, long startedAt)
    {
        if (!_logger.IsEnabled(LogLevel.Information))
        {
            return;
        }

        var responseTimeMs = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

        LogRequestCompleted(context.TraceIdentifier, context.Response.StatusCode, responseTimeMs);
    }

    private void LogHealthFailure(HttpContext context, long startedAt)
    {
        var statusCode = context.Response.StatusCode;
        if (statusCode is >= 200 and < 300)
        {
            return;
        }

        var responseTimeMs = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

        LogHealthCheckFailed(context.Request.Path.Value, statusCode, responseTimeMs);
    }

    // Neither template has headers, so no deny-list has to be kept current. Adding one undoes that.
    // No client address either: the message reaches Sentry as breadcrumb text the PII scrubber never sees.
    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Information,
        Message = "incoming request {RequestId} {Method} {Url} {Hostname}")]
    private partial void LogIncomingRequest(
        string requestId,
        string method,
        string url,
        string? hostname);

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Information,
        Message = "request completed {RequestId} {StatusCode} {ResponseTimeMs}")]
    private partial void LogRequestCompleted(string requestId, int statusCode, double responseTimeMs);

    [LoggerMessage(
        EventId = 3,
        Level = LogLevel.Warning,
        Message = "health check failed {Path} {StatusCode} {ResponseTimeMs}")]
    private partial void LogHealthCheckFailed(string? path, int statusCode, double responseTimeMs);
}

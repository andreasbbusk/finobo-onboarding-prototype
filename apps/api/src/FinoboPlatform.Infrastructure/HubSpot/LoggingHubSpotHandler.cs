using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>The development stand-in at the socket: logs what a call would send, then fails it as not configured.</summary>
internal sealed partial class LoggingHubSpotHandler : HttpMessageHandler
{
    // A field rather than a captured primary-constructor parameter, because the
    // LoggerMessage source generator resolves the logger by looking for one.
    private readonly ILogger<LoggingHubSpotHandler> _logger;

    /// <summary>Creates the stand-in.</summary>
    public LoggingHubSpotHandler(ILogger<LoggingHubSpotHandler> logger) => _logger = logger;

    /// <summary>Logs the call instead of sending it.</summary>
    /// <exception cref="HubSpotException">Always, as <see cref="HubSpotFailureKind.NotConfigured"/>.</exception>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var operation = HubSpotMessageOptions.OperationOf(request);
        LogNotSent(request.Method, operation);

        return Task.FromException<HttpResponseMessage>(
            new HubSpotException(operation, HubSpotFailureKind.NotConfigured));
    }

    // Method and operation only: the path and body carry the contact.
    [LoggerMessage(
        EventId = 61,
        Level = LogLevel.Information,
        Message = "HubSpot (dev stub, no access token, not sent) {Method} {Operation}")]
    private partial void LogNotSent(HttpMethod method, string operation);
}

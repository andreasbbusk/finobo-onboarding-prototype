using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.Logging;
using PostHog;

namespace FinoboPlatform.Infrastructure.Telemetry.PostHog;

/// <summary>PostHog adapter for <see cref="IAnalyticsClient"/>.</summary>
internal sealed partial class PostHogAnalyticsClient : IAnalyticsClient
{
    private readonly IPostHogClient _postHog;

    private readonly AnalyticsOptions _options;

    // A field rather than a captured primary-constructor parameter, because the
    // LoggerMessage source generator resolves the logger by looking for one.
    private readonly ILogger<PostHogAnalyticsClient> _logger;

    /// <summary>Creates the adapter.</summary>
    public PostHogAnalyticsClient(
        IPostHogClient postHog,
        AnalyticsOptions options,
        ILogger<PostHogAnalyticsClient> logger)
    {
        _postHog = postHog;
        _options = options;
        _logger = logger;
    }

    /// <summary>Captures one event, and swallows a provider failure into the log.</summary>
    public void Capture(
        string distinctId,
        string eventName,
        IReadOnlyDictionary<string, object>? properties = null)
    {
        try
        {
            _postHog.Capture(
                distinctId,
                eventName,
                AnalyticsProperties.WithOrigin(properties, _options.Environment));
        }
#pragma warning disable CA1031 // Best-effort: analytics is a side effect of a request that already succeeded.
        catch (Exception error)
#pragma warning restore CA1031
        {
            LogCaptureFailed(error, eventName);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "PostHog capture failed for {EventName}")]
    private partial void LogCaptureFailed(Exception error, string eventName);
}

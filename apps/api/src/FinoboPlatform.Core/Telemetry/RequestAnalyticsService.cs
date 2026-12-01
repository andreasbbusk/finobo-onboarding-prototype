using FinoboPlatform.Core.Telemetry.Interfaces;

namespace FinoboPlatform.Core.Telemetry;

/// <summary>
/// Captures analytics for the browser behind the current request, as PostHog knows it. The web tier sends
/// both ids as headers only with statistics consent, so without them nothing is captured.
/// <c>docs/api/shared/telemetry/analytics.md</c>.
/// </summary>
/// <param name="analytics">The client every event goes through.</param>
/// <param name="distinctId">The browser's PostHog distinct id, which the event is keyed on.</param>
/// <param name="sessionId">The browser's PostHog session id, so the event joins that session and its replay.</param>
public sealed class RequestAnalyticsService(IAnalyticsClient analytics, string? distinctId, string? sessionId)
{
    // The reserved property PostHog joins an event to a session and its replay by.
    private const string SessionIdProperty = "$session_id";

    /// <summary>The browser's PostHog distinct id, when the request carried one.</summary>
    public string? DistinctId { get; } = distinctId;

    /// <summary>The browser's PostHog session id, when the request carried one.</summary>
    public string? SessionId { get; } = sessionId;

    /// <summary>Captures <paramref name="eventName"/> against the browser, and nothing without a distinct id.</summary>
    /// <param name="eventName">One of the <see cref="AnalyticsEvent"/> constants.</param>
    /// <param name="properties">Event properties. The event carries a copy, with the session id added when the request carried one.</param>
    public void Capture(string eventName, IReadOnlyDictionary<string, object> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);

        if (DistinctId is not { Length: > 0 } id)
        {
            return;
        }

        var eventProperties = new Dictionary<string, object>(properties, StringComparer.Ordinal);

        if (SessionId is { Length: > 0 } session)
        {
            eventProperties[SessionIdProperty] = session;
        }

        analytics.Capture(id, eventName, eventProperties);
    }
}

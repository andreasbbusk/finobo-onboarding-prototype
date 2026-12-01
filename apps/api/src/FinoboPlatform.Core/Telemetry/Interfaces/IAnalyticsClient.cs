namespace FinoboPlatform.Core.Telemetry.Interfaces;

/// <summary>
/// Server-side product analytics, behind a port <c>Core</c> owns. Fire-and-forget: it
/// must never throw into a request handler. <c>docs/api/shared/telemetry/analytics.md</c>.
/// </summary>
public interface IAnalyticsClient
{
    /// <summary>Records one event, fire-and-forget.</summary>
    /// <param name="distinctId">The PostHog distinct id: the account id, or the verified phone before an account exists.</param>
    /// <param name="eventName">One of the <see cref="AnalyticsEvent"/> constants.</param>
    /// <param name="properties">Event properties. Must not carry PII or KYC values.</param>
    void Capture(
        string distinctId,
        string eventName,
        IReadOnlyDictionary<string, object>? properties = null);
}

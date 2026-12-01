using FinoboPlatform.Core.Telemetry.Interfaces;

namespace FinoboPlatform.Infrastructure.Telemetry.PostHog;

/// <summary>
/// The soft-disabled analytics client, resolved when no PostHog project token is set.
/// See <c>docs/api/shared/telemetry/analytics.md</c>.
/// </summary>
internal sealed class NullAnalyticsClient : IAnalyticsClient
{
    /// <summary>Captures nothing.</summary>
    public void Capture(
        string distinctId,
        string eventName,
        IReadOnlyDictionary<string, object>? properties = null)
    {
        // Deliberately nothing.
    }
}

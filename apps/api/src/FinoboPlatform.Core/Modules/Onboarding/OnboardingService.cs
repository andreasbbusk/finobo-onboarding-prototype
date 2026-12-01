using FinoboPlatform.Core.Telemetry;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Onboarding;

/// <summary>The pre-account funnel's economic-check answer. See <c>docs/api/modules/onboarding.md</c>.</summary>
public sealed partial class OnboardingService(
    RequestAnalyticsService requestAnalytics,
    ILogger<OnboardingService> logger)
{
    /// <summary>
    /// Records a pre-account caller's answer to the economic check. It cannot fail: a throw from the
    /// analytics event is logged and the endpoint still answers 204.
    /// </summary>
    /// <param name="accepted"><c>false</c> when the caller declined the check.</param>
    public void AcceptEconomicCheck(bool accepted)
    {
        LogEconomicCheckAnswered(accepted);

        // Either answer completes the lead (D194); without consent there are no browser ids and nothing is sent.
        try
        {
            requestAnalytics.Capture(
                AnalyticsEvent.OnboardingLeadSubmittedFull,
                new Dictionary<string, object>(StringComparer.Ordinal) { ["accepted_economic_check"] = accepted });

            // Under the names and property the browser used to send, so its insights keep working (D199).
            requestAnalytics.Capture(
                accepted ? AnalyticsEvent.CalculatorEconomicCheckAccepted : AnalyticsEvent.CalculatorEconomicCheckDeclined,
                new Dictionary<string, object>(StringComparer.Ordinal) { ["accepted"] = accepted });
        }
        catch (Exception failure)
        {
            // Deliberately wide: the handoff is best-effort and the endpoint's contract is
            // that it answers 204 either way.
            LogLeadHandoffFailed(failure);
        }
    }

    // The number is deliberately not on this line. Log lines here are not redacted on the
    // way out, and the house rule is that a line meant to be queried in bulk carries no
    // caller-supplied value; the number is reachable through the analytics event above.
    [LoggerMessage(
        EventId = 30,
        Level = LogLevel.Information,
        Message = "Pre-account economic check answer recorded {AcceptedEconomicCheck}")]
    private partial void LogEconomicCheckAnswered(bool acceptedEconomicCheck);

    [LoggerMessage(
        EventId = 31,
        Level = LogLevel.Error,
        Message = "Pre-account onboarding: full lead handoff failed")]
    private partial void LogLeadHandoffFailed(Exception failure);
}

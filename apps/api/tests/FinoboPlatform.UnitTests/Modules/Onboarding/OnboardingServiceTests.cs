using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Onboarding;

/// <summary>The economic-check answer one layer below HTTP.</summary>
public sealed class OnboardingServiceTests
{
    [Theory]
    [InlineData(true, AnalyticsEvent.CalculatorEconomicCheckAccepted)]
    [InlineData(false, AnalyticsEvent.CalculatorEconomicCheckDeclined)]
    public void Either_answer_to_the_economic_check_captures_the_lead_and_the_answer_against_the_posthog_id(bool accepted, string answerEvent)
    {
        var (service, analytics) = Build("ph-1");

        service.AcceptEconomicCheck(accepted);

        Assert.Equal([AnalyticsEvent.OnboardingLeadSubmittedFull, answerEvent], analytics.Captured.Select(captured => captured.Name));
        Assert.All(analytics.Captured, captured => Assert.Equal("ph-1", captured.DistinctId));
        Assert.Equal(accepted, analytics.Captured[0].Properties?["accepted_economic_check"]);
        Assert.Equal(new Dictionary<string, object> { ["accepted"] = accepted }, analytics.Captured[1].Properties);
    }

    [Theory]
    [InlineData("session-1")]
    [InlineData(null)]
    [InlineData("")]
    public void Both_economic_check_events_carry_the_posthog_session_id_only_when_one_was_sent(string? sessionId)
    {
        var (service, analytics) = Build("ph-1", sessionId);

        service.AcceptEconomicCheck(accepted: true);

        Assert.Equal(2, analytics.Captured.Count);
        Assert.All(
            analytics.Captured,
            captured => Assert.Equal(sessionId is { Length: > 0 } ? sessionId : null, captured.Properties!.GetValueOrDefault("$session_id")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void An_answer_without_a_posthog_id_captures_nothing(string? posthogDistinctId)
    {
        var (service, analytics) = Build(posthogDistinctId, "session-1");

        service.AcceptEconomicCheck(accepted: true);

        Assert.Empty(analytics.Captured);
    }

    private static (OnboardingService Service, RecordingAnalyticsClient Analytics) Build(
        string? distinctId,
        string? sessionId = null)
    {
        var analytics = new RecordingAnalyticsClient();
        var service = new OnboardingService(
            new RequestAnalyticsService(analytics, distinctId, sessionId),
            new RecordingLogger<OnboardingService>());

        return (service, analytics);
    }
}

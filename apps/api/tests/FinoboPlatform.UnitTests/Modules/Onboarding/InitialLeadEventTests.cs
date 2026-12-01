using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Onboarding;

/// <summary>The initial lead's PostHog event, in the shape v4's <c>conversion_guld</c> had.</summary>
public sealed class InitialLeadEventTests
{
    private const string PosthogDistinctId = "ph-1";

    private readonly RecordingAnalyticsClient _analytics = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_lead_is_captured_against_its_posthog_id_carrying_whether_attribution_arrived(bool hasAttribution)
    {
        InitialLeadEvent.Capture(Requesting(PosthogDistinctId), new InitialLead(hasAttribution));

        var captured = Assert.Single(_analytics.Captured);
        Assert.Equal(AnalyticsEvent.OnboardingLeadSubmittedInitial, captured.Name);
        Assert.Equal(PosthogDistinctId, captured.DistinctId);
        Assert.Equal(hasAttribution, captured.Properties!["has_attribution"]);
    }

    [Fact]
    public void A_lead_carries_its_utm_parameters_on_the_event_and_the_person()
    {
        var utm = new UtmParameters("google", "cpc", "refi", Term: null, Content: "");

        InitialLeadEvent.Capture(Requesting(PosthogDistinctId), new InitialLead(HasAttribution: true, utm));

        var properties = Assert.Single(_analytics.Captured).Properties!;
        var expected = new Dictionary<string, object>
        {
            ["utm_source"] = "google",
            ["utm_medium"] = "cpc",
            ["utm_campaign"] = "refi",
        };
        Assert.All(expected, entry => Assert.Equal(entry.Value, properties[entry.Key]));
        Assert.False(properties.ContainsKey("utm_term"));
        Assert.False(properties.ContainsKey("utm_content"));
        Assert.Equal(expected, properties["$set"]);
        Assert.Equal(
            new Dictionary<string, object>
            {
                ["$initial_utm_source"] = "google",
                ["$initial_utm_medium"] = "cpc",
                ["$initial_utm_campaign"] = "refi",
            },
            properties["$set_once"]);
    }

    [Fact]
    public void A_lead_without_utm_parameters_sets_no_person_properties()
    {
        var utm = new UtmParameters(null, null, null, null, null);

        InitialLeadEvent.Capture(Requesting(PosthogDistinctId), new InitialLead(HasAttribution: true, utm));

        var properties = Assert.Single(_analytics.Captured).Properties!;
        Assert.False(properties.ContainsKey("$set"));
        Assert.False(properties.ContainsKey("$set_once"));
    }

    [Theory]
    [InlineData("session-1")]
    [InlineData(null)]
    [InlineData("")]
    public void A_lead_carries_the_posthog_session_id_only_when_one_was_sent(string? sessionId)
    {
        InitialLeadEvent.Capture(Requesting(PosthogDistinctId, sessionId), new InitialLead(HasAttribution: true));

        var captured = Assert.Single(_analytics.Captured);
        Assert.Equal(sessionId is { Length: > 0 } ? sessionId : null, captured.Properties!.GetValueOrDefault("$session_id"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_lead_without_a_posthog_id_captures_nothing(string? posthogDistinctId)
    {
        InitialLeadEvent.Capture(Requesting(posthogDistinctId, "session-1"), new InitialLead(HasAttribution: true));

        Assert.Empty(_analytics.Captured);
    }

    /// <summary>The request's analytics, as the browser's forwarded ids leave it.</summary>
    private RequestAnalyticsService Requesting(string? distinctId, string? sessionId = null) =>
        new(_analytics, distinctId, sessionId);
}

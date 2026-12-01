using FinoboPlatform.Core.Telemetry;

namespace FinoboPlatform.Core.Modules.Onboarding;

/// <summary>
/// <c>onboarding_lead_submitted_initial</c>, captured when the contact step hands in the lead: the moment
/// HubSpot gets it too, so both count the same leads.
/// </summary>
public static class InitialLeadEvent
{
    /// <summary>Captures <paramref name="lead"/>. Without statistics consent there are no browser ids and nothing is sent (D193).</summary>
    public static void Capture(RequestAnalyticsService analytics, InitialLead lead)
    {
        ArgumentNullException.ThrowIfNull(analytics);
        ArgumentNullException.ThrowIfNull(lead);

        var properties = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["has_attribution"] = lead.HasAttribution,
        };
        AddCampaign(properties, lead.Utm);
        analytics.Capture(AnalyticsEvent.OnboardingLeadSubmittedInitial, properties);
    }

    // The shape of v4's conversion_guld: the campaign on the event, on the person, and once as
    // the person's first touch.
    private static void AddCampaign(Dictionary<string, object> properties, UtmParameters? utm)
    {
        var campaign = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (name, value) in new[]
        {
            ("utm_source", utm?.Source),
            ("utm_medium", utm?.Medium),
            ("utm_campaign", utm?.Campaign),
            ("utm_term", utm?.Term),
            ("utm_content", utm?.Content),
        })
        {
            if (value is { Length: > 0 })
            {
                campaign[name] = value;
                properties[name] = value;
            }
        }

        if (campaign.Count == 0)
        {
            return;
        }

        properties["$set"] = campaign;
        properties["$set_once"] = campaign.ToDictionary(
            entry => "$initial_" + entry.Key,
            entry => entry.Value,
            StringComparer.Ordinal);
    }
}

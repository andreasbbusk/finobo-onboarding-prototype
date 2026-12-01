using System.Globalization;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.HubSpotUpload.Writes;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload.Writes;

public sealed class LeadWriteTests
{
    private const string TrackedUrl =
        "https://finobo.dk/laan?gclid=G-1&utm_source=google&_gl=1*x1*_ga*MTIz&fbclid=F-1&UTM_Medium=cpc&_hsenc=H-1#top";

    private const string TrackedUrlWithoutLinker =
        "https://finobo.dk/laan?gclid=G-1&utm_source=google&fbclid=F-1&UTM_Medium=cpc&_hsenc=H-1#top";

    private const string CampaignOnlyUrl = "https://finobo.dk/laan?utm_source=google&UTM_Medium=cpc";

    private static readonly DateTimeOffset Now =
        DateTimeOffset.Parse("2026-10-15T12:00:00+02:00", CultureInfo.InvariantCulture);

    private static readonly LeadContact Contact = new()
    {
        FirstName = " Anna ",
        LastName = "Jensen",
        Email = "  Anna.Jensen@Example.DK ",
        Phone = "+4512345678",
    };

    private static readonly string[] Campaign =
        ["utm_source__c", "utm_medium__c", "utm_campaign__c", "utm_content__c", "landing_page"];

    private static readonly string[] VisitChoices =
        ["page_location", "cookie_consent_marketing", "cookie_consent_statistics"];

    private static readonly string[] StatisticsIds = ["ga", "ga_session", "posthog_distinct_id"];

    private static readonly string[] MarketingIds =
    [
        "gclid", "gclid__c", "fbclid", "ttclid", "fbp", "fbc", "gcl_au", "ttp", "li_fat_id", "np_partnership_attr",
        "hubspot_user_token", "client_ip_address", "client_user_agent",
    ];

    [Fact]
    public void The_lead_is_written_under_its_normalised_email_with_exactly_its_contact_and_conversion()
    {
        var write = LeadWrite.From(new LeadSubmission { Contact = Contact }, Now);

        Assert.Equal("anna.jensen@example.dk", write.Email);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["firstname"] = "Anna",
                ["lastname"] = "Jensen",
                ["country"] = "Danmark",
                ["phone"] = "+45 12 34 56 78",
                ["konverteringspunkt__c"] = "Platform_Onboarding",
                ["quiz_navn__c"] = "Platform Onboarding",
                ["dato_for_seneste_marketing_h_ndelse__c"] = "1792022400000",
                ["hs_legal_basis"] = "Freely given consent from contact",
                ["hs_marketable_status"] = "true",
            },
            write.Properties);
    }

    // 00:30 in Copenhagen is still the day before in UTC, in summer time and in winter time.
    [Theory]
    [InlineData("2026-07-15T00:30:00+02:00", "1784073600000")]
    [InlineData("2026-01-15T00:30:00+01:00", "1768435200000")]
    public void The_marketing_event_date_is_the_danish_day_at_midnight_utc(string submittedAt, string date)
    {
        var at = DateTimeOffset.Parse(submittedAt, CultureInfo.InvariantCulture);

        var write = LeadWrite.From(new LeadSubmission { Contact = Contact }, at);

        Assert.Equal(date, write.Properties["dato_for_seneste_marketing_h_ndelse__c"]);
    }

    // Empty is what the request's trimmed, optional phone arrives as when the field was blank.
    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void A_lead_without_a_phone_sends_no_phone_property(string? phone)
    {
        var write = LeadWrite.From(new LeadSubmission { Contact = Contact with { Phone = phone } }, Now);

        Assert.DoesNotContain("phone", write.Properties.Keys);
    }

    [Fact]
    public void With_both_consents_the_attribution_and_visit_map_to_the_portals_property_names()
    {
        var write = Lead(Visit(marketing: true, statistics: true));

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["utm_source__c"] = "google",
                ["utm_medium__c"] = "cpc",
                ["utm_campaign__c"] = "autumn",
                ["utm_content__c"] = "banner",
                ["landing_page"] = "https://finobo.dk/?utm_source=google",
                ["ga"] = "GA1.1.1",
                ["ga_session"] = "GS1.1.1",
                ["gclid"] = "gclid-1",
                ["gclid__c"] = "gclid-1",
                ["fbclid"] = "fbclid-1",
                ["ttclid"] = "ttclid-1",
                ["fbp"] = "fb.1.1",
                ["fbc"] = "fb.1.2",
                ["gcl_au"] = "1.1.1",
                ["ttp"] = "ttp-1",
                ["li_fat_id"] = "li-1",
                ["np_partnership_attr"] = "partner-7",
                ["hubspot_user_token"] = "hutk-1",
                ["page_location"] = "https://finobo.dk/onboarding",
                ["cookie_consent_marketing"] = "true",
                ["cookie_consent_statistics"] = "true",
                ["client_ip_address"] = "203.0.113.9",
                ["client_user_agent"] = "Mozilla/5.0",
                ["posthog_distinct_id"] = "ph-1",
            },
            AddedByAttributionAndVisit(write));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Each_consent_adds_exactly_the_identifiers_it_covers(bool marketing, bool statistics)
    {
        var write = Lead(Visit(marketing, statistics));

        string[] expected =
            [.. Campaign, .. VisitChoices, .. statistics ? StatisticsIds : [], .. marketing ? MarketingIds : []];
        Assert.Equal(expected.Order(), AddedByAttributionAndVisit(write).Keys.Order());
    }

    [Fact]
    public void Without_a_visit_there_is_no_consent_and_only_the_campaign_data_is_sent()
    {
        var write = LeadWrite.From(
            new LeadSubmission { Contact = Contact, Attribution = Attribution() with { LandingPage = TrackedUrl } },
            Now);

        Assert.Equal(Campaign.Order(), AddedByAttributionAndVisit(write).Keys.Order());
        Assert.Equal(CampaignOnlyUrl, write.Properties["landing_page"]);
    }

    [Fact]
    public void Without_marketing_consent_a_page_url_keeps_only_its_page_and_campaign_parameters()
    {
        var write = LeadWithPageUrls(TrackedUrl, Visit(marketing: false, statistics: true));

        Assert.Equal(CampaignOnlyUrl, write.Properties["landing_page"]);
        Assert.Equal(CampaignOnlyUrl, write.Properties["page_location"]);
    }

    [Theory]
    [InlineData(TrackedUrl, TrackedUrlWithoutLinker)]
    [InlineData("https://finobo.dk/?_gl=1*x1*_ga*MTIz#top", "https://finobo.dk/#top")]
    public void With_marketing_consent_only_a_page_url_loses_only_its_google_linker(string url, string sent)
    {
        var write = LeadWithPageUrls(url, Visit(marketing: true, statistics: false));

        Assert.Equal(sent, write.Properties["landing_page"]);
        Assert.Equal(sent, write.Properties["page_location"]);
    }

    [Fact]
    public void With_both_consents_a_page_url_is_sent_whole()
    {
        var write = LeadWithPageUrls(TrackedUrl, Visit(marketing: true, statistics: true));

        Assert.Equal(TrackedUrl, write.Properties["landing_page"]);
        Assert.Equal(TrackedUrl, write.Properties["page_location"]);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("finobo.dk/laan")]
    public void A_page_url_that_is_not_an_absolute_http_url_is_not_sent(string url)
    {
        var write = LeadWithPageUrls(url, Visit(marketing: true, statistics: true));

        Assert.DoesNotContain(write.Properties.Keys, key => key is "landing_page" or "page_location");
    }

    [Theory]
    [InlineData("undefined")]
    [InlineData(" NULL ")]
    public void A_tracking_id_left_as_template_text_is_not_sent(string text)
    {
        var attribution = Attribution() with
        {
            Gclid = text,
            Fbclid = text,
            Ttclid = text,
            Ga = text,
            GaSession = text,
            Fbp = text,
            Fbc = text,
            GclAu = text,
            Ttp = text,
            LiFatId = text,
            NpPartnershipAttr = text,
        };

        var write = LeadWrite.From(
            new LeadSubmission { Contact = Contact, Attribution = attribution, Visit = Visit(true, true) },
            Now);

        Assert.Equal(
            ["client_ip_address", "client_user_agent", "hubspot_user_token", "posthog_distinct_id"],
            StatisticsIds.Concat(MarketingIds).Where(write.Properties.ContainsKey).Order());
    }

    [Fact]
    public void The_campaign_fields_click_ids_and_hubspot_token_are_sent_as_plain_text()
    {
        const string Marked = "\u0007<b>c</b>javascript:onclick=p\u200Bc";
        var attribution = new LeadAttribution
        {
            UtmSource = Marked,
            UtmMedium = Marked,
            UtmCampaign = Marked,
            UtmContent = Marked,
            Gclid = Marked,
            Fbclid = Marked,
            Ttclid = Marked,
            Hutk = Marked,
        };

        var write = LeadWrite.From(
            new LeadSubmission { Contact = Contact, Attribution = attribution, Visit = Visit(true, false) },
            Now);

        Assert.All(
            [
                "utm_source__c", "utm_medium__c", "utm_campaign__c", "utm_content__c", "gclid", "gclid__c", "fbclid",
                "ttclid", "hubspot_user_token",
            ],
            name => Assert.Equal("cpc", write.Properties[name]));
    }

    private static ContactWrite Lead(LeadVisit? visit) =>
        LeadWrite.From(new LeadSubmission { Contact = Contact, Attribution = Attribution(), Visit = visit }, Now);

    private static ContactWrite LeadWithPageUrls(string url, LeadVisit visit) =>
        LeadWrite.From(
            new LeadSubmission
            {
                Contact = Contact,
                Attribution = Attribution() with { LandingPage = url },
                Visit = visit with { PageLocation = url },
            },
            Now);

    private static Dictionary<string, string> AddedByAttributionAndVisit(ContactWrite write)
    {
        var contactOnly = LeadWrite.From(new LeadSubmission { Contact = Contact }, Now);

        return write.Properties
            .Where(property => !contactOnly.Properties.ContainsKey(property.Key))
            .ToDictionary(StringComparer.Ordinal);
    }

    private static LeadAttribution Attribution() => new()
    {
        UtmSource = "google",
        UtmMedium = "cpc",
        UtmCampaign = "autumn",
        UtmContent = "banner",
        Gclid = " gclid-1 ",
        Fbclid = "fbclid-1",
        Ttclid = "ttclid-1",
        Hutk = "hutk-1",
        NpPartnershipAttr = "partner-7",
        Ga = "GA1.1.1",
        GaSession = "GS1.1.1",
        Fbp = "fb.1.1",
        Fbc = "fb.1.2",
        GclAu = "1.1.1",
        Ttp = "ttp-1",
        LiFatId = "li-1",
        LandingPage = "https://finobo.dk/?utm_source=google",
    };

    private static LeadVisit Visit(bool marketing, bool statistics) => new()
    {
        CookieConsentMarketing = marketing,
        CookieConsentStatistics = statistics,
        PageLocation = "https://finobo.dk/onboarding",
        UserAgent = "Mozilla/5.0",
        PosthogDistinctId = "ph-1",
        ClientIp = "203.0.113.9",
    };
}

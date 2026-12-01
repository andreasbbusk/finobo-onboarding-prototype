using System.Net;
using System.Text.Json.Nodes;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.HubSpot;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.Telemetry;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

/// <summary><c>POST /onboarding/lead</c> at the wire: public, rate limited, handed to the HubSpot upload, and counted in PostHog.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OnboardingLeadTests
{
    private const string LeadPath = "/onboarding/lead";

    private const string LeadBody =
        """
        {"contact":{"firstName":"Åse","lastName":"Bjørnholm","email":"aase@finobo.dk",
         "consents":[{"consentType":"customer_service_communication","granted":true}]},
         "attribution":{"utmSource":"google","npPartnershipAttr":"partner-42"}}
        """;

    private const string ContactOnlyBody =
        """
        {"contact":{"firstName":"Åse","lastName":"Bjørnholm","email":"aase@finobo.dk",
         "consents":[{"consentType":"marketing_information","granted":true}]}}
        """;

    private const string ForwardedAddress = "203.0.113.77";

    private const string PosthogDistinctId = "ph-1";

    /// <summary>Every field the lead carries, each within its cap.</summary>
    private const string FullLeadBody =
        """
        {"contact":{"firstName":"Åse","lastName":"Bjørnholm","email":"aase@finobo.dk","phone":"+4522334455",
          "consents":[{"consentType":"marketing_information","granted":true}]},
         "attribution":{"utmSource":"google","utmMedium":"cpc","utmCampaign":"spring","utmTerm":"lan",
          "utmContent":"ad-1","gclid":"g-1","fbclid":"f-1","ttclid":"t-1","hutk":"h-1",
          "npPartnershipAttr":"partner-42","ga":"GA1.1.1","gaSession":"GS1.1.1","fbp":"fb.1.1","fbc":"fb.1.2",
          "gclAu":"1.1.1","ttp":"ttp-1","liFatId":"li-1","landingPage":"https://finobo.dk/?utm_source=google"},
         "visit":{"cookieConsentMarketing":true,"cookieConsentStatistics":false,
          "pageLocation":"https://app.finobo.dk/onboarding","userAgent":"Mozilla/5.0","posthogDistinctId":"ph-1"}}
        """;

    /// <summary><see cref="FullLeadBody"/> as the upload is handed it, sent with <see cref="ForwardedAddress"/>.</summary>
    private static readonly LeadSubmission FullLead = new()
    {
        Contact = new LeadContact
        {
            FirstName = "Åse",
            LastName = "Bjørnholm",
            Email = "aase@finobo.dk",
            Phone = "+4522334455",
        },
        Attribution = new LeadAttribution
        {
            UtmSource = "google",
            UtmMedium = "cpc",
            UtmCampaign = "spring",
            UtmContent = "ad-1",
            Gclid = "g-1",
            Fbclid = "f-1",
            Ttclid = "t-1",
            Hutk = "h-1",
            NpPartnershipAttr = "partner-42",
            Ga = "GA1.1.1",
            GaSession = "GS1.1.1",
            Fbp = "fb.1.1",
            Fbc = "fb.1.2",
            GclAu = "1.1.1",
            Ttp = "ttp-1",
            LiFatId = "li-1",
            LandingPage = "https://finobo.dk/?utm_source=google",
        },
        Visit = new LeadVisit
        {
            CookieConsentMarketing = true,
            CookieConsentStatistics = false,
            PageLocation = "https://app.finobo.dk/onboarding",
            UserAgent = "Mozilla/5.0",
            PosthogDistinctId = "ph-1",
            ClientIp = ForwardedAddress,
        },
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Each capped string in the lead, by its path in the body, and its cap.</summary>
    public static TheoryData<string, int> CappedFields => new()
    {
        { "contact.firstName", 120 },
        { "contact.lastName", 120 },
        { "contact.email", 100 },
        { "attribution.utmSource", 255 },
        { "attribution.utmMedium", 255 },
        { "attribution.utmCampaign", 255 },
        { "attribution.utmTerm", 255 },
        { "attribution.utmContent", 255 },
        { "attribution.gclid", 255 },
        { "attribution.fbclid", 500 },
        { "attribution.ttclid", 500 },
        { "attribution.hutk", 64 },
        { "attribution.npPartnershipAttr", 500 },
        { "attribution.ga", 200 },
        { "attribution.gaSession", 200 },
        { "attribution.fbp", 200 },
        { "attribution.fbc", 500 },
        { "attribution.gclAu", 200 },
        { "attribution.ttp", 200 },
        { "attribution.liFatId", 500 },
        { "attribution.landingPage", 2000 },
        { "visit.pageLocation", 2000 },
        { "visit.userAgent", 512 },
        { "visit.posthogDistinctId", 200 },
    };

    [Theory]
    [MemberData(nameof(CappedFields))]
    public async Task Lead_takes_a_string_at_its_cap_and_refuses_one_past_it(string path, int cap)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var atCap = await PostAsync(host, LeadWith(path, Sized(path, cap)));
        using var pastCap = await PostAsync(host, LeadWith(path, Sized(path, cap + 1)));

        Assert.Equal(HttpStatusCode.NoContent, atCap.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, pastCap.StatusCode);
    }

    [Theory]
    [InlineData(10, HttpStatusCode.NoContent)]
    [InlineData(11, HttpStatusCode.BadRequest)]
    public async Task Lead_takes_at_most_ten_consent_decisions(int count, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var decisions = new JsonArray(
            [.. Enumerable.Range(0, count).Select(_ => (JsonNode)new JsonObject { ["consentType"] = "one_to_one", ["granted"] = true })]);

        using var response = await PostAsync(host, LeadWith("contact.consents", decisions));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Lead_refuses_a_null_consent_decision()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await PostAsync(host, LeadWith("contact.consents", JsonNode.Parse("[null]")!));
        var error = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", BadRequestException.RequestValidationFailed), (error.Code, error.Message));
    }

    [Theory]
    [InlineData("cookieConsentMarketing")]
    [InlineData("cookieConsentStatistics")]
    public async Task Lead_refuses_a_visit_without_both_cookie_consents(string consent)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(FullLeadBody)!;
        body["visit"]!.AsObject().Remove(consent);

        using var response = await PostAsync(host, body.ToJsonString());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Lead_answers_204_without_a_proof_or_a_number_and_writes_nothing_to_onboarding()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await PostAsync(host, LeadBody);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(Cancellation));
        Assert.Empty(host.Analytics.Captured);
        Assert.Empty(host.OnboardingRepository.Calls);
    }

    [Theory]
    [InlineData("""[{"consentType":"marketing_information","granted":true}]""", 1)]
    [InlineData("""[{"consentType":"marketing_information","granted":false}]""", 0)]
    [InlineData("""[{"consentType":"one_to_one","granted":true}]""", 0)]
    public async Task Lead_reaches_the_upload_only_with_marketing_consent_and_answers_204_either_way(
        string consents,
        int uploaded)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await PostAsync(host, LeadWith("contact.consents", JsonNode.Parse(consents)!));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(uploaded, host.HubSpotUpload.Leads.Count);
    }

    [Theory]
    [InlineData("""[{"consentType":"marketing_information","granted":true}]""")]
    [InlineData("""[{"consentType":"one_to_one","granted":true}]""")]
    public async Task Lead_records_the_initial_lead_event_against_the_posthog_id_with_or_without_marketing_consent(string consents)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await PostWithPosthogIdsAsync(host, LeadWith("contact.consents", JsonNode.Parse(consents)!));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var captured = Assert.Single(host.Analytics.Captured);
        Assert.Equal(AnalyticsEvent.OnboardingLeadSubmittedInitial, captured.Name);
        Assert.Equal(PosthogDistinctId, captured.DistinctId);
        Assert.Equal(true, captured.Properties!["has_attribution"]);
        Assert.Equal("google", captured.Properties["utm_source"]);
        Assert.Equal("session-1", captured.Properties["$session_id"]);
    }

    [Theory]
    [InlineData("utmSource", true)]
    [InlineData("utmMedium", true)]
    [InlineData("utmCampaign", true)]
    [InlineData("utmTerm", true)]
    [InlineData("utmContent", true)]
    [InlineData("gclid", true)]
    [InlineData("fbclid", true)]
    [InlineData("ttclid", true)]
    [InlineData("hutk", true)]
    [InlineData("npPartnershipAttr", false)]
    [InlineData("ga", false)]
    [InlineData("gaSession", false)]
    [InlineData("fbp", false)]
    [InlineData("fbc", false)]
    [InlineData("gclAu", false)]
    [InlineData("ttp", false)]
    [InlineData("liFatId", false)]
    [InlineData("landingPage", false)]
    public async Task Lead_counts_only_the_campaign_fields_as_attribution(string field, bool counted)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(ContactOnlyBody)!;
        body["attribution"] = new JsonObject { [field] = "value-1" };

        using var response = await PostWithPosthogIdsAsync(host, body.ToJsonString());

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(counted, Assert.Single(host.Analytics.Captured).Properties!["has_attribution"]);
    }

    [Fact]
    public async Task Lead_reports_no_attribution_when_the_browser_sent_none()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await PostWithPosthogIdsAsync(host, ContactOnlyBody);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(false, Assert.Single(host.Analytics.Captured).Properties!["has_attribution"]);
    }

    [Fact]
    public async Task Lead_without_marketing_consent_logs_one_line_that_carries_no_email()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await PostAsync(host, LeadBody);

        var line = Assert.Single(host.Logs.Records, log => log.Category == typeof(MarketingConsentGate).FullName);
        Assert.Equal(LogLevel.Information, line.Level);
        Assert.DoesNotContain("aase@finobo.dk", line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["{OriginalFormat}"], line.Fields.Keys);
    }

    [Fact]
    public async Task Lead_hands_the_upload_every_field_and_the_forwarded_client_ip()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await PostForwardedAsync(host, OnboardingApiHost.ProxySecret);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equivalent(FullLead, Assert.Single(host.HubSpotUpload.Leads), strict: true);
    }

    [Fact]
    public async Task Lead_hands_the_upload_no_forwarded_client_ip_the_proxy_secret_does_not_prove()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await PostForwardedAsync(host, "not-the-proxy-secret");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var visit = Assert.Single(host.HubSpotUpload.Leads).Visit;
        Assert.NotNull(visit);
        // A TestServer request has no socket, so the connection IP the resolver falls back to is absent.
        Assert.Null(visit.ClientIp);
    }

    [Fact]
    public async Task Lead_hands_the_upload_no_attribution_or_visit_where_the_browser_sent_none()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await PostAsync(host, ContactOnlyBody);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var lead = Assert.Single(host.HubSpotUpload.Leads);
        Assert.Null(lead.Attribution);
        Assert.Null(lead.Visit);
    }

    [Theory]
    [InlineData("""{"attribution":{"utmSource":"google"}}""")]
    [InlineData("""{"contact":{"firstName":"Åse","lastName":"Bjørnholm","email":"aase@finobo.dk","consents":[]}}""")]
    [InlineData("""{"contact":{"firstName":"Åse","lastName":"Bjørnholm","email":"a@b","consents":[{"consentType":"one_to_one","granted":true}]}}""")]
    public async Task Lead_answers_400_for_a_contact_the_contract_refuses(string body)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await PostAsync(host, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorEnvelopeView.ReadAsync(response)).Code);
    }

    [Fact]
    public async Task Lead_answers_429_once_the_per_minute_limit_is_spent()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        for (var attempt = 0; attempt < RateLimits.SubmitLead.PermitLimit; attempt++)
        {
            using var accepted = await PostAsync(host, LeadBody);
            Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        }

        using var refused = await PostAsync(host, LeadBody);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("too_many_requests", (await ErrorEnvelopeView.ReadAsync(refused)).Code);
        Assert.True(refused.Headers.Contains("Retry-After"));
    }

    /// <summary>A string of <paramref name="length"/> characters that is valid for the field apart from its length.</summary>
    private static string Sized(string path, int length) =>
        path.EndsWith("email", StringComparison.Ordinal)
            ? new string('a', length - "@finobo.dk".Length) + "@finobo.dk"
            : new string('x', length);

    /// <summary>The full lead with the field at a dotted <paramref name="path"/> replaced.</summary>
    private static string LeadWith(string path, JsonNode value)
    {
        var body = JsonNode.Parse(FullLeadBody)!;
        var segments = path.Split('.');
        var parent = segments[..^1].Aggregate(body, (node, segment) => node[segment]!);
        parent[segments[^1]] = value;

        return body.ToJsonString();
    }

    private static Task<HttpResponseMessage> PostAsync(OnboardingApiHost host, string body) =>
        host.Client.SendAsync(OnboardingApiHost.Anonymous(HttpMethod.Post, LeadPath, body), Cancellation);

    // As the web tier forwards them for a caller with statistics consent.
    private static Task<HttpResponseMessage> PostWithPosthogIdsAsync(OnboardingApiHost host, string body)
    {
        var request = OnboardingApiHost.Anonymous(HttpMethod.Post, LeadPath, body);
        request.Headers.Add(PlatformHeaders.PosthogDistinctId, PosthogDistinctId);
        request.Headers.Add(PlatformHeaders.PosthogSessionId, "session-1");

        return host.Client.SendAsync(request, Cancellation);
    }

    /// <summary>The full lead with <see cref="ForwardedAddress"/> forwarded under <paramref name="proxySecret"/>.</summary>
    private static Task<HttpResponseMessage> PostForwardedAsync(OnboardingApiHost host, string proxySecret)
    {
        var request = OnboardingApiHost.Anonymous(HttpMethod.Post, LeadPath, FullLeadBody);
        request.Headers.Add(PlatformHeaders.ClientIp, ForwardedAddress);
        request.Headers.Add(PlatformHeaders.ProxySecret, proxySecret);

        return host.Client.SendAsync(request, Cancellation);
    }
}

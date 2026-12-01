using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.HubSpot;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Telemetry;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

/// <summary>
/// The economic-check endpoint at the wire, over scripted stores.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OnboardingEndpointTests
{
    private const string EconomicCheckPath = "/onboarding/economic-check";

    private const string PosthogDistinctId = "ph-1";

    private const string EconomicCheckBody =
        """
        {"acceptedEconomicCheck":true,"email":"ny.kunde@finobo.dk",
         "consents":[{"consentType":"marketing_information","granted":true}],
         "result":{"monthlySavings":1200,"yearlySavings":14400,
         "debtReduction":50000,"freeEquity":250000,"newMonthlyPayment":9000}}
        """;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Economic_check_answers_204_and_captures_either_answer_against_the_posthog_id(bool accepted)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            WithPosthogIds(OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, EconomicCheckAnswer(accepted))));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(Cancellation));
        var leadEvent = Assert.Single(host.Analytics.Captured, capture => capture.Name == AnalyticsEvent.OnboardingLeadSubmittedFull);
        Assert.Equal(PosthogDistinctId, leadEvent.DistinctId);
        Assert.Equal(accepted, leadEvent.Properties?["accepted_economic_check"]);
        Assert.Equal("session-1", leadEvent.Properties?["$session_id"]);
    }

    [Fact]
    public async Task Economic_check_without_a_result_captures_the_answer_and_queues_nothing()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(EconomicCheckBody)!.AsObject();
        body.Remove("result");

        using var response = await SendAsync(
            host,
            WithPosthogIds(OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, body.ToJsonString())));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(
            [AnalyticsEvent.OnboardingLeadSubmittedFull, AnalyticsEvent.CalculatorEconomicCheckAccepted],
            host.Analytics.Captured.Select(capture => capture.Name));
        Assert.Empty(host.HubSpotUpload.EconomicChecks);
    }

    [Fact]
    public async Task Economic_check_answers_204_when_the_handoff_throws()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Analytics.Failure = new InvalidOperationException("analytics is down");

        using var response = await SendAsync(
            host,
            WithPosthogIds(OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, EconomicCheckBody)));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Economic_check_answers_204_without_a_posthog_id_and_captures_nothing()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, EconomicCheckBody));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(host.Analytics.Captured);
    }

    [Theory]
    [InlineData(100, HttpStatusCode.NoContent)]
    [InlineData(101, HttpStatusCode.BadRequest)]
    public async Task Economic_check_takes_an_email_of_at_most_100_characters(int length, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var email = new string('a', length - "@finobo.dk".Length) + "@finobo.dk";

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(
                HttpMethod.Post,
                EconomicCheckPath,
                EconomicCheckBody.Replace("ny.kunde@finobo.dk", email, StringComparison.Ordinal)));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Economic_check_answers_400_without_an_email()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(
                HttpMethod.Post,
                EconomicCheckPath,
                EconomicCheckBody.Replace("\"email\":\"ny.kunde@finobo.dk\",", string.Empty, StringComparison.Ordinal)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Analytics.Captured);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Economic_check_queues_the_requests_email_and_answer_under_marketing_consent(bool accepted)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, EconomicCheckWith("acceptedEconomicCheck", accepted)));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(("ny.kunde@finobo.dk", accepted), Assert.Single(host.HubSpotUpload.EconomicChecks));
    }

    [Theory]
    [InlineData("""[{"consentType":"marketing_information","granted":false}]""")]
    [InlineData("""[{"consentType":"one_to_one","granted":true}]""")]
    public async Task Economic_check_without_marketing_consent_queues_nothing_and_logs_one_line_without_identifiers(
        string consents)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, EconomicCheckWith("consents", JsonNode.Parse(consents))));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(host.HubSpotUpload.EconomicChecks);
        var line = Assert.Single(host.Logs.Records, log => log.Category == typeof(MarketingConsentGate).FullName);
        Assert.Equal(LogLevel.Information, line.Level);
        Assert.DoesNotContain("ny.kunde@finobo.dk", line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["{OriginalFormat}"], line.Fields.Keys);
    }

    [Fact]
    public async Task Economic_check_answers_400_without_consents()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(EconomicCheckBody)!.AsObject();
        body.Remove("consents");

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, body.ToJsonString()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.HubSpotUpload.EconomicChecks);
    }

    [Fact]
    public async Task No_endpoint_is_served_without_the_authorization_middleware()
    {
        await using var host = await OnboardingApiHost.StartAsync(OnboardingApiHost.LiveProof(), guarded: false);

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, EconomicCheckBody));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(host.OnboardingRepository.Calls);
    }

    [Fact]
    public async Task A_null_list_item_is_a_bad_request()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(EconomicCheckBody)!;
        body["consents"] = JsonNode.Parse("[null]");

        using var response = await SendAsync(
            host, OnboardingApiHost.Proved(HttpMethod.Post, EconomicCheckPath, body.ToJsonString()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", BadRequestException.RequestValidationFailed), await ErrorAsync(response));
    }

    [Fact]
    public async Task Economic_check_answers_403_without_a_proof()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host,
            OnboardingApiHost.Anonymous(HttpMethod.Post, EconomicCheckPath, EconomicCheckBody));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(host.Analytics.Captured);
    }

    /// <summary>Adds the browser's PostHog ids, as the web tier forwards them for a caller with statistics consent.</summary>
    private static HttpRequestMessage WithPosthogIds(HttpRequestMessage request)
    {
        request.Headers.Add(PlatformHeaders.PosthogDistinctId, PosthogDistinctId);
        request.Headers.Add(PlatformHeaders.PosthogSessionId, "session-1");
        return request;
    }

    /// <summary><see cref="EconomicCheckBody"/> with its top-level <paramref name="field"/> replaced.</summary>
    private static string EconomicCheckWith(string field, JsonNode? value)
    {
        var body = JsonNode.Parse(EconomicCheckBody)!;
        body[field] = value;

        return body.ToJsonString();
    }

    private static string EconomicCheckAnswer(bool accepted) =>
        EconomicCheckBody.Replace(
            "\"acceptedEconomicCheck\":true",
            accepted ? "\"acceptedEconomicCheck\":true" : "\"acceptedEconomicCheck\":false",
            StringComparison.Ordinal);

    /// <summary>
    /// Sends the request and disposes it only afterwards: disposed earlier, its content goes with it
    /// and a request with a body arrives without one.
    /// </summary>
    private static async Task<HttpResponseMessage> SendAsync(OnboardingApiHost host, HttpRequestMessage request)
    {
        using (request)
        {
            return await host.Client.SendAsync(request, Cancellation);
        }
    }

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");

        return (error.GetProperty("code").GetString() ?? string.Empty,
                error.GetProperty("message").GetString() ?? string.Empty);
    }

}

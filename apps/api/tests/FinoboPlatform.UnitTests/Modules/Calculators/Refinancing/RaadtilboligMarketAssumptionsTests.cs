using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Infrastructure.Raadtilbolig.Rates;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Examples;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.Logging;
using Xunit;
using static FinoboPlatform.UnitTests.Support.Hosts.RaadtilboligTestHost;

namespace FinoboPlatform.UnitTests.Modules.Calculators.Refinancing;

/// <summary>
/// The market from Raadtilbolig's rate quotes, through the real registration and transport with a handler at the
/// socket: the recorded quotes replayed, the requests that ask for them, and the fallback on every failure.
/// </summary>
public sealed class RaadtilboligMarketAssumptionsTests
{
    private const string RatesUrl = "https://api.raadtilbolig.dk/v3/rates";

    // The principal M1's recorded set was asked for: its total debt.
    private const decimal RecordedPrincipal = 2_450_000m;

    private const string NoUsableQuotes = """
        {"quotes":[
          {"institute":"Jyske Realkredit","loan_variant":"FKort","available":true,"interest_rate":2.89,"contribution_rate":0.0},
          {"institute":"Totalkredit","loan_variant":"F1","available":false,"unavailable_reason":"no price"}]}
        """;

    // Each part is usable on its own; together they pass the engine's 100 %.
    private const string RateAboveTheRange = """
        {"quotes":[{"institute":"Totalkredit","loan_variant":"FKort","available":true,"interest_rate":99.5,"contribution_rate":1.0}]}
        """;

    /// <summary>Bounds a call that should have hit its deadline, so a hang fails instead of stalling the suite.</summary>
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(5);

    private static readonly Dictionary<string, FailureRow> FailureRows = new()
    {
        ["a refused connection"] = new((_, _) => throw new HttpRequestException("refused"), "network", null),
        ["a server error"] = new(Answer(HttpStatusCode.InternalServerError, "down"), "http", 500),
        ["a rate limit"] = new(Answer(HttpStatusCode.TooManyRequests, "slow down"), "http", 429),
        ["a 404"] = new(Answer(HttpStatusCode.NotFound, string.Empty), "http", 404),
        ["a body that is not JSON"] = new(Answer(HttpStatusCode.OK, "<html>gateway</html>"), "invalid_body", null),
        ["a body whose shape moved"] = new(Answer(HttpStatusCode.OK, """{"quotes":5}"""), "unexpected_shape", null),
        ["no quotes at all"] = new(Answer(HttpStatusCode.OK, """{"quotes":null}"""), "unexpected_shape", null),
        ["no usable variable quote"] = new(Answer(HttpStatusCode.OK, NoUsableQuotes), "no_usable_variable_quote", null),
        ["a rate the engine refuses"] = new(Answer(HttpStatusCode.OK, RateAboveTheRange), "rate_out_of_range", null),
    };

    // Example 1's loans owe 2,450,000 on each property. 80 % of the value priced caps that debt on every 2,500,000
    // property: at 2,000,000 where it is taken as it is, and at 2,160,000 where the customer's value is raised 8 %.
    private static readonly Dictionary<string, (CalculatorProperty Property, decimal PricedValue, decimal Principal)>
        PricedRows = new()
        {
            ["example 1's public valuation of 4,000,000 in 5000"] =
                (SpecExample.One.Request().Property, 4_000_000m, 2_450_000m),
            ["an AVM of 2,500,000 in 6800"] = (In6800(ValueSource.Avm), 2_500_000m, 2_000_000m),
            ["a last sale of 2,500,000 in 6800"] = (In6800(ValueSource.LastSale), 2_500_000m, 2_000_000m),
            ["a value of 2,500,000 in 6800 entered by the customer"] =
                (In6800(ValueSource.UserInput), 2_700_000m, 2_160_000m),
        };

    public static TheoryData<string> PricedProperties => [.. PricedRows.Keys];

    public static TheoryData<string> Failures => [.. FailureRows.Keys];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static decimal RecordedValue =>
        RecordedRateQuotes.Request()["property"]!["value"]!.GetValue<decimal>();

    [Fact]
    public async Task Takes_the_cheapest_usable_quote_of_the_recorded_set()
    {
        // Jyske FKort's 2.89 % would win on its contribution of 0.
        var benchmark = Quoted(3.11m, "Realkredit Danmark", "FKort");
        using var host = RaadtilboligTestHost.With(Replaying());

        var market = await host.Rates.CurrentAsync(RecordedValue, RecordedPrincipal, Cancellation);

        Assert.Equal(
            (benchmark.RatePercent, MarketSource.Raadtilbolig, benchmark.Loan),
            (market.BenchmarkRatePercent, market.Source, market.BenchmarkQuote));
        Assert.Same((await ConfiguredAsync(host)).BondPriceTable, market.BondPriceTable);
        Assert.Empty(host.RatesLog.Entries);
    }

    [Fact]
    public async Task Asks_once_exactly_as_recorded_when_the_debt_is_within_the_lending_limit()
    {
        using var host = RaadtilboligTestHost.With(Replaying());

        await host.Rates.CurrentAsync(RecordedValue, RecordedPrincipal, Cancellation);

        var call = Assert.Single(host.ApiCalls);
        Assert.Equal(
            (HttpMethod.Post, RatesUrl, "Bearer test-token"),
            (call.Method, call.Uri.AbsoluteUri, call.Authorization));
        Assert.True(JsonNode.DeepEquals(RecordedRateQuotes.Request(), Sent(host)));
    }

    [Fact]
    public async Task Caps_the_principal_at_80_percent_of_the_value_it_is_given_and_changes_nothing_else()
    {
        using var host = RaadtilboligTestHost.With(Replaying());

        await host.Rates.CurrentAsync(1_305_919m, RecordedPrincipal, Cancellation);

        // 80 % of 1,305,919 lies below the debt of 2,450,000, and its fraction pins the principal as sent unrounded.
        Assert.True(JsonNode.DeepEquals(Asking(1_305_919m, 1_044_735.2m), Sent(host)));
    }

    // M1's 4,000,000 lends 2,400,000 at 60 %, below its debt of 2,450,000.
    [Fact]
    public async Task Caps_the_principal_at_the_configured_lending_limit_and_keeps_that_limit_in_the_live_market()
    {
        using var host = RaadtilboligTestHost.With(Replaying(), lendingLimitPercent: 60m);

        var market = await host.Rates.CurrentAsync(RecordedValue, RecordedPrincipal, Cancellation);

        Assert.Equal((MarketSource.Raadtilbolig, 60m), (market.Source, market.LendingLimitPercent));
        Assert.True(JsonNode.DeepEquals(Asking(4_000_000m, 2_400_000m), Sent(host)));
    }

    [Theory]
    [MemberData(nameof(PricedProperties))]
    public async Task Is_asked_by_the_director_at_the_value_after_any_uplift_and_caps_the_principal_at_80_percent_of_it(
        string row)
    {
        var (property, pricedValue, principal) = PricedRows[row];
        using var host = RaadtilboligTestHost.With(Replaying());
        var request = SpecExample.One.Request() with { Property = property };

        await new RefinancingDirector(host.Rates, TestZones.Approved).CalculateAsync(request, Cancellation);

        Assert.True(JsonNode.DeepEquals(Asking(pricedValue, principal), Sent(host)));
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Falls_back_to_the_configured_market_with_one_warning_of_codes_only(string failure)
    {
        var (answer, reason, status) = FailureRows[failure];
        using var host = RaadtilboligTestHost.With(IssuingThen(answer));

        var market = await host.Rates.CurrentAsync(RecordedValue, RecordedPrincipal, Cancellation);

        Assert.Same(await ConfiguredAsync(host), market);
        AssertOneCodedWarning(host, reason, status);
    }

    [Fact]
    public async Task Falls_back_as_a_timeout_when_the_quote_outlasts_its_budget()
    {
        using var host = RaadtilboligTestHost.With(
            NeverAnswering(),
            configure: options => options.TotalTimeout = TimeSpan.FromMinutes(1),
            ratesTimeout: TimeSpan.FromSeconds(1));

        var market = await host.Rates
            .CurrentAsync(RecordedValue, RecordedPrincipal, Cancellation)
            .WaitAsync(Guard, Cancellation);

        Assert.Same(await ConfiguredAsync(host), market);
        Assert.Single(host.ApiCalls);
        AssertOneCodedWarning(host, "timeout", status: null);
    }

    [Fact]
    public async Task Falls_back_as_a_timeout_when_an_attempt_outlasts_the_transport()
    {
        using var host = RaadtilboligTestHost.With(
            NeverAnswering(),
            configure: options =>
            {
                options.AttemptTimeout = TimeSpan.FromMilliseconds(50);
                options.TotalTimeout = TimeSpan.FromMilliseconds(200);
            });

        var market = await host.Rates
            .CurrentAsync(RecordedValue, RecordedPrincipal, Cancellation)
            .WaitAsync(Guard, Cancellation);

        Assert.Same(await ConfiguredAsync(host), market);
        AssertOneCodedWarning(host, "timeout", status: null);
    }

    [Fact]
    public async Task Falls_back_without_a_request_when_the_provider_is_not_configured()
    {
        using var host = RaadtilboligTestHost.With(Replaying(), configure: options => options.CognitoClientSecret = null);

        var market = await host.Rates.CurrentAsync(RecordedValue, RecordedPrincipal, Cancellation);

        Assert.Same(await ConfiguredAsync(host), market);
        Assert.Empty(host.Handler.Requests);
        AssertOneCodedWarning(host, "not_configured", status: null);
    }

    [Theory]
    [InlineData(0, 2_450_000)]
    [InlineData(4_000_000, 0)]
    public async Task Gives_the_configured_market_for_a_principal_of_0_without_asking_or_warning(
        int propertyValue,
        int totalDebt)
    {
        using var host = RaadtilboligTestHost.With(Replaying());

        var market = await host.Rates.CurrentAsync(propertyValue, totalDebt, Cancellation);

        Assert.Same(await ConfiguredAsync(host), market);
        Assert.Empty(host.Handler.Requests);
        Assert.Empty(host.RatesLog.Entries);
    }

    [Fact]
    public async Task Sends_a_refused_rates_call_once_rather_than_retrying_it()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.ServiceUnavailable, "down"));

        await host.Rates.CurrentAsync(RecordedValue, RecordedPrincipal, Cancellation);

        // A 503 is transient, so only the method keeps it from the retry an address lookup would get.
        Assert.Single(host.ApiCalls);
        AssertOneCodedWarning(host, "http", 503);
    }

    [Fact]
    public async Task A_caller_that_cancels_is_not_handed_the_fallback()
    {
        using var host = RaadtilboligTestHost.With(
            IssuingThen((_, _) => Task.FromResult(RecordingHttpHandler.StalledBody())),
            configure: options => options.TotalTimeout = TimeSpan.FromMinutes(1));
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        caller.CancelAfter(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Rates
            .CurrentAsync(RecordedValue, RecordedPrincipal, caller.Token)
            .WaitAsync(Guard, Cancellation));
        Assert.Empty(host.RatesLog.Entries);
    }

    private static void AssertOneCodedWarning(RaadtilboligTestHost host, string reason, int? status)
    {
        var line = Assert.Single(host.RatesLog.Entries);

        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal(reason, line.Fields["Reason"]);
        Assert.Equal(status, (int?)line.Fields["Status"]);
        Assert.Equal(["Reason", "Status", "{OriginalFormat}"], line.Fields.Keys.Order(StringComparer.Ordinal));
    }

    private static Task<MarketAssumptions> ConfiguredAsync(RaadtilboligTestHost host) =>
        host.Configured.CurrentAsync(RecordedValue, RecordedPrincipal, Cancellation);

    private static QuotedRate Quoted(decimal ratePercent, string institute, string variant) =>
        new(ratePercent, new QuotedLoan(institute, variant));

    private static CalculatorProperty In6800(ValueSource source) => new(new CalculatorValuation(2_500_000m, source), 6800);

    private static JsonNode Asking(decimal propertyValue, decimal principal)
    {
        var request = RecordedRateQuotes.Request();
        request["property"]!["value"] = propertyValue;
        request["principal"] = principal;

        return request;
    }

    private static JsonNode? Sent(RaadtilboligTestHost host) => JsonNode.Parse(Assert.Single(host.ApiCalls).Body!);

    private static Func<RecordedRequest, CancellationToken, Task<HttpResponseMessage>> Answer(
        HttpStatusCode status,
        string body) =>
        (_, _) => Task.FromResult(RecordingHttpHandler.Response(status, body));

    /// <summary>A handler that issues the token and answers each rates call with M1's recorded set.</summary>
    private static RecordingHttpHandler Replaying() =>
        IssuingThen(HttpStatusCode.OK, RecordedRateQuotes.Response());

    /// <summary>A handler that issues the token and holds every rates call until it is cancelled.</summary>
    private static RecordingHttpHandler NeverAnswering() =>
        IssuingThen(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);

            throw new UnreachableException();
        });

    /// <summary>One way a rates call fails, and the warning its fallback gives.</summary>
    private sealed record FailureRow(
        Func<RecordedRequest, CancellationToken, Task<HttpResponseMessage>> Answer,
        string Reason,
        int? Status);
}

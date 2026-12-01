using System.Text.Json.Nodes;
using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using FinoboPlatform.UnitTests.Support.Examples;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Calculators;

/// <summary>
/// A stored run rebuilt from nothing but its audited input gives back its stored result, so a run can be
/// recomputed with the rules and the market it ran with. The input is read field by field rather than
/// deserialized, so the test proves the stored JSON is enough on its own.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class CalculatorAuditRecomputeTests(PlatformDatabaseFixture database)
{
    // A market and zones unlike the configured defaults, so a recompute that ignored either audit would differ.
    private static readonly Dictionary<string, string?> Market = new(StringComparer.Ordinal)
    {
        ["Calculators:Refinancing:Zones:MajorCityUpliftPercent"] = "11",
        ["Calculators:Refinancing:Zones:MajorCityPostcodes"] = "8000-8270",
        ["Calculators:Refinancing:BenchmarkRatePercent"] = "3.5",
        ["Calculators:Refinancing:BondPrices:0:RatePercent"] = "3",
        ["Calculators:Refinancing:BondPrices:0:Price"] = "94",
        ["Calculators:Refinancing:BondPrices:1:RatePercent"] = "4",
        ["Calculators:Refinancing:BondPrices:1:Price"] = "99",
    };

    private static readonly Dictionary<string, string?> RaadtilboligMarket =
        new(Market.Concat(RecordedRaadtilbolig.Settings), StringComparer.Ordinal)
        {
            ["Calculators:Refinancing:UseRaadtilboligRates"] = "true",
        };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_stored_run_recomputed_from_its_audit_gives_its_stored_result_and_figures()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        await RunForCallerAsync(subject.AuthUserId);
        var (runId, input) = await NewestAuditOfAsync(subject.PersonId);

        var calculation = Rebuilt(input, postcode: null);
        var recomputed = calculation.Calculate();

        Assert.Equal(AuditedComposition(input), calculation.Composition.Steps.Select(step => (step.Step, step.Strategy)));
        Assert.Equal(input["composition"]!["rulesVersion"]!.GetValue<string>(), calculation.Composition.RulesVersion);
        Assert.True(await StoredOutputEqualsAsync(runId, CalculatorRows.Output(recomputed)));
        Assert.Equal(await StoredFiguresAsync(runId), RefinancingFigures.Of(recomputed));
    }

    [Fact]
    public async Task A_run_on_Raadtilbolig_rates_recomputed_from_its_audit_gives_its_stored_result_and_figures()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        await RunForCallerAsync(subject.AuthUserId, RaadtilboligMarket, RecordedRaadtilbolig.Swap);
        var (runId, input) = await NewestAuditOfAsync(subject.PersonId);

        var recomputed = Rebuilt(input, postcode: null).Calculate();

        // M1's recorded quote: Realkredit Danmark's FKort at 3.11 %.
        Assert.Equal(
            (MarketSource.Raadtilbolig, 3.11m, new QuotedLoan("Realkredit Danmark", "FKort")),
            (recomputed.Market.Source, recomputed.Market.BenchmarkRatePercent, recomputed.Market.BenchmarkQuote));
        Assert.True(await StoredOutputEqualsAsync(runId, CalculatorRows.Output(recomputed)));
        Assert.Equal(await StoredFiguresAsync(runId), RefinancingFigures.Of(recomputed));
    }

    // The control: the comparison above can fail, so its passing is evidence rather than a tautology.
    [Fact]
    public async Task A_recompute_from_an_altered_input_does_not_match_the_stored_result()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        await RunForCallerAsync(subject.AuthUserId);
        var (runId, input) = await NewestAuditOfAsync(subject.PersonId);

        // 8000 is on the configured major-city list and 5000 is not, so the move changes the uplift.
        var altered = Rebuilt(input, postcode: 8000).Calculate();

        Assert.False(await StoredOutputEqualsAsync(runId, CalculatorRows.Output(altered)));
    }

    /// <summary>The audited input as the builder takes it, optionally at another postcode.</summary>
    private static RefinancingCalculation Rebuilt(JsonObject input, int? postcode)
    {
        var property = input["property"]!;
        var market = input["market"]!;

        return new RefinancingCalculationBuilder(
                new PropertyInput(
                    Number(property["value"]),
                    Named<ValueSource>(property["valueSource"]),
                    postcode ?? property["postcode"]!.GetValue<int>()),
                [.. input["loans"]!.AsArray().Select(entry => LoanOf(entry!["loan"]!))],
                new MarketAssumptions(
                    Number(market["benchmarkRatePercent"]),
                    Number(market["lendingLimitPercent"]),
                    new BondPriceTable(market["bondPriceTable"]!["points"]!.AsArray()
                        .Select(point => new BondPricePoint(Number(point!["ratePercent"]), Number(point["price"])))),
                    Named<MarketSource>(market["source"]),
                    QuoteOf(market["benchmarkQuote"])),
                ZonesOf(input["zones"]!))
            .Build();
    }

    private static QuotedLoan? QuoteOf(JsonNode? quote) =>
        quote is null ? null : new(quote["institute"]!.GetValue<string>(), quote["variant"]!.GetValue<string>());

    private static ZoneUplifts ZonesOf(JsonNode zones) =>
        new(
            Number(zones["majorCityUpliftPercent"]),
            Number(zones["unknownUpliftPercent"]),
            [
                .. zones["majorCityPostcodes"]!.AsArray().Select(range =>
                    new PostcodeRange(range!["first"]!.GetValue<int>(), range["last"]!.GetValue<int>())),
            ]);

    private static ExistingLoan LoanOf(JsonNode loan) =>
        new(
            Named<LoanCategory>(loan["loanCategory"]),
            Named<RateType>(loan["rateType"]),
            Named<Repayment>(loan["repayment"]),
            Number(loan["ratePercent"]),
            loan["remainingTermYears"]!.GetValue<int>(),
            Number(loan["remainingDebt"]));

    private static IEnumerable<(string Step, string Strategy)> AuditedComposition(JsonObject input) =>
        input["composition"]!["steps"]!.AsArray()
            .Select(step => (step!["step"]!.GetValue<string>(), step["strategy"]!.GetValue<string>()));

    private static decimal Number(JsonNode? node) => node!.GetValue<decimal>();

    // The audit spells enum members in snake case, so the underscores go before the name is matched.
    private static TEnum Named<TEnum>(JsonNode? node)
        where TEnum : struct, Enum =>
        Enum.Parse<TEnum>(node!.GetValue<string>().Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true);

    private async Task RunForCallerAsync(
        Guid authUserId,
        IReadOnlyDictionary<string, string?>? market = null,
        Action<IServiceCollection>? services = null)
    {
        await using var host = await LiveOnboardingHost.StartAsync(database, market ?? Market, services);
        await using var scope = host.Services.CreateAsyncScope();

        // Example 1's value as the customer entered it, so it takes an uplift, in 5000, which the configured zones
        // leave off the major-city list.
        var request = SpecExample.One.Request() with
        {
            Property = new(new CalculatorValuation(4_000_000m, ValueSource.UserInput), 5000),
        };
        var run = await scope.ServiceProvider
            .GetRequiredService<ICalculatorRunner>()
            .RunForCallerAsync(authUserId, request, Cancellation);

        Assert.True(run.Persisted);
    }

    private async Task<(Guid RunId, JsonObject Input)> NewestAuditOfAsync(Guid personId)
    {
        var (runId, input) = await database.NewestAuditAsync(personId, CalculatorKeys.Refinancing, Cancellation);

        return (runId, JsonNode.Parse(input)!.AsObject());
    }

    // Compared by Postgres as jsonb, which ignores key order and compares numbers by value.
    private Task<bool> StoredOutputEqualsAsync(Guid runId, string output) =>
        database.QueryAsServiceRole(services => services.Context().Database
            .SqlQueryRaw<bool>(
                """select output = @output as "Value" from platform.calculator_audit where run_id = @run_id""",
                new NpgsqlParameter("output", NpgsqlDbType.Jsonb) { Value = output },
                new NpgsqlParameter("run_id", NpgsqlDbType.Uuid) { Value = runId })
            .SingleAsync(Cancellation));

    private async Task<RefinancingFigures> StoredFiguresAsync(Guid runId)
    {
        var row = await database.QueryAsServiceRole(services => services.Context().CalculatorResultRefinancings
            .AsNoTracking()
            .SingleAsync(stored => stored.RunId == runId, Cancellation));

        return new RefinancingFigures
        {
            CurrentMonthlyPayment = row.CurrentMonthlyPayment,
            NewMonthlyPayment = row.NewMonthlyPayment,
            MonthlySavings = row.MonthlySavings,
            YearlySavings = row.YearlySavings,
            DebtReduction = row.DebtReduction,
            FreeEquity = row.FreeEquity,
            LoanToValue = row.LoanToValue,
        };
    }
}

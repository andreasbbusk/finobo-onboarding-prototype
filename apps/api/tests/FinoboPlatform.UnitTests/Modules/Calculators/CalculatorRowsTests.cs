using System.Text.Json.Nodes;
using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Calculators;

/// <summary>
/// The three jsonb arguments of <c>create_calculator_run</c>. The function reads the refinancing row through
/// <c>jsonb_to_record</c>, so its key set is pinned exactly.
/// </summary>
public sealed class CalculatorRowsTests
{
    // Example 1's loans in the five-point market, so the fixed mortgage is bought back at 102 rather than par, on a
    // value the customer entered, so the audit records an uplift.
    private static readonly PropertyInput Property = new(4_000_000m, ValueSource.UserInput, 7100);

    private static readonly IReadOnlyList<ExistingLoan> Loans = SpecExample.One.Loans;

    private static readonly Guid[] LoanIds =
    [
        Guid.Parse("00000000-0000-4000-8000-000000000001"),
        Guid.Parse("00000000-0000-4000-8000-000000000002"),
        Guid.Parse("00000000-0000-4000-8000-000000000003"),
    ];

    [Fact]
    public void The_refinancing_row_is_snake_case_and_carries_the_shown_figures_and_the_rules_version()
    {
        var row = JsonNode.Parse(CalculatorRows.Refinancing(PricedRun(LoanIds)))!.AsObject();

        Assert.Equal(
            [
                "rules_version", "current_monthly_payment", "new_monthly_payment", "monthly_savings",
                "yearly_savings", "debt_reduction", "free_equity", "loan_to_value",
            ],
            row.Select(member => member.Key));
        Assert.Equal(RefinancingCalculation.RulesVersion, row["rules_version"]!.GetValue<string>());
        Assert.Equal(
            [14_890m, 6_997m, 7_893m, 95_000m, 51_010m, 1_921_010m, 0.5553m],
            row.Skip(1).Select(member => member.Value!.GetValue<decimal>()));
    }

    [Fact]
    public void The_audit_input_holds_the_engine_input_with_each_loans_id_and_enums_by_snake_case_name()
    {
        var input = JsonNode.Parse(CalculatorRows.Input(PricedRun(LoanIds)))!.AsObject();

        Assert.Equal(
            ["property", "loans", "market", "zones", "appliedDefaults", "composition"],
            input.Select(member => member.Key));
        Assert.Equal("user_input", input["property"]!["valueSource"]!.GetValue<string>());
        Assert.Equal(LoanIds, input["loans"]!.AsArray().Select(loan => loan!["loanId"]!.GetValue<Guid>()));
        Assert.Equal("fixed", input["loans"]![0]!["loan"]!["rateType"]!.GetValue<string>());
        Assert.Equal(5, input["market"]!["bondPriceTable"]!["points"]!.AsArray().Count);
        Assert.Equal(80m, input["market"]!["lendingLimitPercent"]!.GetValue<decimal>());
        Assert.Equal("configured", input["market"]!["source"]!.GetValue<string>());
        Assert.Equal(13m, input["zones"]!["majorCityUpliftPercent"]!.GetValue<decimal>());
        Assert.Equal(4, input["zones"]!["majorCityPostcodes"]!.AsArray().Count);
        Assert.Equal("remaining_debt", input["appliedDefaults"]![0]!["field"]!.GetValue<string>());
        Assert.Equal(RefinancingCalculation.RulesVersion, input["composition"]!["rulesVersion"]!.GetValue<string>());
    }

    [Fact]
    public void The_audit_output_is_the_whole_unrounded_result()
    {
        var run = PricedRun(LoanIds);

        var output = JsonNode.Parse(CalculatorRows.Output(run.Calculation.Result))!.AsObject();

        Assert.Equal(
            ["composition", "market", "zones", "current", "conversion", "property", "profiles", "sections"],
            output.Select(member => member.Key));
        Assert.Equal(
            run.Calculation.Result.Profiles[0].Schedule.InitialMonthlyPayment,
            output["profiles"]![0]!["schedule"]!["initialMonthlyPayment"]!.GetValue<decimal>());
        Assert.Equal("high", output["profiles"]![0]!["risk"]!.GetValue<string>());
        Assert.Equal(("unknown", 8m), (
            output["property"]!["zone"]!.GetValue<string>(),
            output["property"]!["upliftPercent"]!.GetValue<decimal>()));
        Assert.Equal(
            ["moved", "moved", "moved"],
            output["profiles"]![0]!["plan"]!["loans"]!.AsArray().Select(decision => decision!.GetValue<string>()));
    }

    [Fact]
    public void A_run_whose_loan_ids_do_not_match_its_loans_is_refused_rather_than_written()
    {
        var misaligned = PricedRun(LoanIds[..2]);

        Assert.Equal(
            CalculatorRows.MisalignedLoanIds,
            Assert.Throws<InvalidOperationException>(() => CalculatorRows.Write(misaligned)).Message);
    }

    // Loans sent rather than stored have no platform.loan row, so the audit has no id to name them by.
    [Fact]
    public void A_run_over_loans_sent_rather_than_stored_audits_every_loan_with_no_id()
    {
        var run = PricedRun([]);

        var auditedLoans = JsonNode.Parse(CalculatorRows.Input(run))!["loans"]!.AsArray();

        Assert.Equal(Loans.Count, auditedLoans.Count);
        Assert.All(auditedLoans, loan => Assert.Null(loan!["loanId"]));
        Assert.Equal("fixed", auditedLoans[0]!["loan"]!["rateType"]!.GetValue<string>());
    }

    // The applied default is invented for the row; the engine input above has none of its own.
    private static CalculatedRun PricedRun(IReadOnlyList<Guid> loanIds)
    {
        var result = new RefinancingCalculationBuilder(Property, Loans, TestMarkets.FivePointMarket, TestZones.Approved)
            .Build()
            .Calculate();
        var appliedDefaults = ExistingLoans.From([new StatedLoan
        {
            Category = "banklaan",
            RateType = "variabel",
            Repayment = "afdrag",
            RatePercent = 7.5m,
            RemainingTermYears = 10,
            RemainingDebt = null,
            MonthlyPayment = null,
        }]).AppliedDefaults;

        return CalculatedRun.Of(loanIds, new RefinancingOutcome.Calculated(Property, Loans, appliedDefaults, result));
    }
}

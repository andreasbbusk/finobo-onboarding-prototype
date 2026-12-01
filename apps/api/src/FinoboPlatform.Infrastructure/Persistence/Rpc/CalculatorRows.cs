using System.Text.Json.Serialization;
using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;

namespace FinoboPlatform.Infrastructure.Persistence.Rpc;

/// <summary>
/// The three jsonb arguments <c>platform.create_calculator_run</c> reads.
/// See <c>docs/api/reference/postgres-functions.md</c>.
/// </summary>
internal static class CalculatorRows
{
    /// <summary>What a run whose loan ids do not match its loans fails with.</summary>
    internal const string MisalignedLoanIds = "A calculator run needs one loan id per calculated loan, or none.";

    /// <summary>The three arguments of one run.</summary>
    /// <exception cref="InvalidOperationException">The run carries loan ids, but not one per loan.</exception>
    internal static CalculatorRunWrite Write(CalculatedRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return new CalculatorRunWrite(Input(run), Output(run.Calculation.Result), Refinancing(run));
    }

    /// <summary>
    /// <c>p_input</c>: everything the engine was given, each loan with its id or a null one, plus the defaults that
    /// filled the loans' gaps and the rules it ran with, so the run can be recomputed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The run carries loan ids, but not one per loan.</exception>
    internal static string Input(CalculatedRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        RequireOneIdPerLoanOrNone(run);

        var calculation = run.Calculation;

        return PersistenceJson.SerializeAudit(
            new InputRow(
                calculation.Property,
                [.. calculation.Loans.Select((loan, position) => new InputLoanRow(LoanIdAt(run, position), loan))],
                calculation.Result.Market,
                calculation.Result.Zones,
                calculation.AppliedDefaults,
                calculation.Result.Composition));
    }

    /// <summary><c>p_output</c>: everything the engine worked out, unrounded.</summary>
    internal static string Output(RefinancingResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return PersistenceJson.SerializeAudit(result);
    }

    /// <summary><c>p_refinancing</c>: the figures the run showed, and the rules version behind them.</summary>
    internal static string Refinancing(CalculatedRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        var figures = run.Figures;

        return PersistenceJson.Serialize(new RefinancingRow(
            run.Calculation.Result.Composition.RulesVersion,
            figures.CurrentMonthlyPayment,
            figures.NewMonthlyPayment,
            figures.MonthlySavings,
            figures.YearlySavings,
            figures.DebtReduction,
            figures.FreeEquity,
            figures.LoanToValue));
    }

    // A mismatch is a caller defect; written through, the audit would pair a loan with the wrong id or drop one.
    private static void RequireOneIdPerLoanOrNone(CalculatedRun run)
    {
        if (run.LoanIds.Count != 0 && run.LoanIds.Count != run.Calculation.Loans.Count)
        {
            throw new InvalidOperationException(MisalignedLoanIds);
        }
    }

    private static Guid? LoanIdAt(CalculatedRun run, int position) =>
        run.LoanIds.Count == 0 ? null : run.LoanIds[position];

    private sealed record InputRow(
        PropertyInput Property,
        IReadOnlyList<InputLoanRow> Loans,
        MarketAssumptions Market,
        ZoneUplifts Zones,
        IReadOnlyList<AppliedDefault> AppliedDefaults,
        RefinancingComposition Composition);

    private sealed record InputLoanRow(Guid? LoanId, ExistingLoan Loan);

    // jsonb_to_record binds by key name, so each name has to match the function's column list exactly; a key
    // spelled differently is a NULL that the not-null columns refuse.
    private sealed record RefinancingRow(
        [property: JsonPropertyName("rules_version")] string RulesVersion,
        [property: JsonPropertyName("current_monthly_payment")] decimal CurrentMonthlyPayment,
        [property: JsonPropertyName("new_monthly_payment")] decimal NewMonthlyPayment,
        [property: JsonPropertyName("monthly_savings")] decimal MonthlySavings,
        [property: JsonPropertyName("yearly_savings")] decimal YearlySavings,
        [property: JsonPropertyName("debt_reduction")] decimal DebtReduction,
        [property: JsonPropertyName("free_equity")] decimal FreeEquity,
        [property: JsonPropertyName("loan_to_value")] decimal LoanToValue);
}

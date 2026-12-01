using FinoboPlatform.Core.Modules.Calculators;

namespace FinoboPlatform.UnitTests.Support.Examples;

// Frozen: the approved spec's answers, the option moving only the loans that save money and fit under the lending
// limit, so changing one changes the spec.
/// <summary>The figures of the approved spec's three worked examples, as shown.</summary>
internal static class SpecExampleFigures
{
    /// <summary>Three loans on a public valuation of 4,000,000 in Odense's 5000.</summary>
    internal static RefinancingFigures One { get; } = new()
    {
        CurrentMonthlyPayment = 14_890,
        NewMonthlyPayment = 8_167,
        MonthlySavings = 6_723,
        YearlySavings = 81_000,
        DebtReduction = 0,
        FreeEquity = 1_550_000,
        LoanToValue = 0.6125m,
    };

    /// <summary>One fixed mortgage on an AVM of 2,500,000 off the major-city list.</summary>
    internal static RefinancingFigures Two { get; } = new()
    {
        CurrentMonthlyPayment = 7_588,
        NewMonthlyPayment = 5_000,
        MonthlySavings = 2_588,
        YearlySavings = 32_000,
        DebtReduction = 0,
        FreeEquity = 1_000_000,
        LoanToValue = 0.6m,
    };

    /// <summary>One interest-only bank loan, cheaper as it is, so it stays: on a public valuation off the list.</summary>
    internal static RefinancingFigures Three { get; } = new()
    {
        CurrentMonthlyPayment = 1_500,
        NewMonthlyPayment = 1_500,
        MonthlySavings = 0,
        YearlySavings = 0,
        DebtReduction = 0,
        FreeEquity = 1_200_000,
        LoanToValue = 0.3333m,
    };
}

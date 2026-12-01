using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Summary;

namespace FinoboPlatform.Core.Modules.Calculators;

// Named properties: decimals in a positional record would compile transposed.
/// <summary>The figures a refinancing run shows and stores: amounts in whole kroner, the loan-to-value to 4 decimals.</summary>
public sealed record RefinancingFigures
{
    /// <summary>What today's loans cost together each month.</summary>
    public required decimal CurrentMonthlyPayment { get; init; }

    /// <summary>The new loan's first monthly payment plus what the loans it leaves cost today.</summary>
    public required decimal NewMonthlyPayment { get; init; }

    /// <summary>The saving each month after the refinancing; never negative.</summary>
    public required decimal MonthlySavings { get; init; }

    /// <summary>Twelve months of that saving, rounded up to the whole 1,000.</summary>
    public required decimal YearlySavings { get; init; }

    /// <summary>How far the new principal is below what the loans it moves owe.</summary>
    public required decimal DebtReduction { get; init; }

    /// <summary>The uplifted value less the new debt and the debt on the property it leaves.</summary>
    public required decimal FreeEquity { get; init; }

    /// <summary>Loan-to-value after the refinancing: the new debt and the debt on the property it leaves, over the uplifted value.</summary>
    public required decimal LoanToValue { get; init; }

    /// <summary>The headline figures of an engine result, through its summary.</summary>
    public static RefinancingFigures Of(RefinancingResult result) => Of(RefinancingSummary.Of(result));

    /// <summary>The summary's headline figures.</summary>
    public static RefinancingFigures Of(RefinancingSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        var high = summary.Profile(RiskProfile.High);

        return new RefinancingFigures
        {
            CurrentMonthlyPayment = summary.CurrentMonthlyPayment,
            NewMonthlyPayment = high.MonthlyPayment,
            MonthlySavings = high.MonthlySavings,
            YearlySavings = high.YearlySavings,
            DebtReduction = high.DebtReduction,
            FreeEquity = high.FreeEquity,
            LoanToValue = high.LoanToValue,
        };
    }
}

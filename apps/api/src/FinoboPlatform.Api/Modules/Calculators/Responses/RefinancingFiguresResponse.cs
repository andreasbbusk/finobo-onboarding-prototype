using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Calculators;

namespace FinoboPlatform.Api.Modules.Calculators.Responses;

// Body properties, so no response restates the figures in a positional constructor; `required` keeps each in the
// published required list. Each <summary> becomes the property's openapi.json description, written for a consumer.

/// <summary>The figures every calculator response carries.</summary>
public abstract record RefinancingFiguresResponse
{
    // System.Text.Json writes a derived type's own properties before its base's, so the figures are ordered first.
    private const int FiguresFirst = -1;

    /// <summary>Copies the run's figures.</summary>
    [SetsRequiredMembers]
    private protected RefinancingFiguresResponse(RefinancingFigures figures)
    {
        ArgumentNullException.ThrowIfNull(figures);

        MonthlySavings = figures.MonthlySavings;
        YearlySavings = figures.YearlySavings;
        DebtReduction = figures.DebtReduction;
        FreeEquity = figures.FreeEquity;
        CurrentMonthlyPayment = figures.CurrentMonthlyPayment;
        NewMonthlyPayment = figures.NewMonthlyPayment;
        LoanToValue = figures.LoanToValue;
    }

    /// <summary>Total saving per month after the refinancing, in kroner.</summary>
    [JsonPropertyName("monthlySavings")]
    [JsonPropertyOrder(FiguresFirst)]
    public required decimal MonthlySavings { get; init; }

    /// <summary>Twelve months of the monthly saving, in kroner, rounded up to the whole 1,000.</summary>
    [JsonPropertyName("yearlySavings")]
    [JsonPropertyOrder(FiguresFirst)]
    public required decimal YearlySavings { get; init; }

    /// <summary>How far the new principal is below what the loans it moves owe, in kroner.</summary>
    [JsonPropertyName("debtReduction")]
    [JsonPropertyOrder(FiguresFirst)]
    public required decimal DebtReduction { get; init; }

    /// <summary>
    /// Equity left after the refinancing, in kroner: the uplifted value less the new loan and the loans on the
    /// property that stay. A property-level figure, not the sum of the loans.
    /// </summary>
    [JsonPropertyName("freeEquity")]
    [JsonPropertyOrder(FiguresFirst)]
    public required decimal FreeEquity { get; init; }

    /// <summary>What the current loans cost together per month, in kroner.</summary>
    [JsonPropertyName("currentMonthlyPayment")]
    [JsonPropertyOrder(FiguresFirst)]
    public required decimal CurrentMonthlyPayment { get; init; }

    /// <summary>
    /// Total monthly payment after the refinancing, in kroner: the new loan's first payment plus what the loans
    /// it leaves cost today.
    /// </summary>
    [JsonPropertyName("newMonthlyPayment")]
    [JsonPropertyOrder(FiguresFirst)]
    public required decimal NewMonthlyPayment { get; init; }

    /// <summary>
    /// Loan-to-value after the refinancing: the new loan and the loans on the property that stay, over the uplifted
    /// value. A fraction rounded to 4 decimals, so 0.5735 is 57.35 %; above 1 when the debt exceeds the value. 0 also
    /// means the property had no value.
    /// </summary>
    [JsonPropertyName("loanToValue")]
    [JsonPropertyOrder(FiguresFirst)]
    public required decimal LoanToValue { get; init; }
}

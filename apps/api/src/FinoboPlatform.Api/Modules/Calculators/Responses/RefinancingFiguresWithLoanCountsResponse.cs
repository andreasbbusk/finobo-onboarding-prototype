using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Calculators;

namespace FinoboPlatform.Api.Modules.Calculators.Responses;

/// <summary>The figures of a calculation just run, with the loan counts, which no stored run keeps.</summary>
public abstract record RefinancingFiguresWithLoanCountsResponse : RefinancingFiguresResponse
{
    /// <summary>Copies the run's figures and loan counts.</summary>
    [SetsRequiredMembers]
    private protected RefinancingFiguresWithLoanCountsResponse(RefinancingFigures figures, LoanCounts loanCounts)
        : base(figures)
    {
        ArgumentNullException.ThrowIfNull(loanCounts);

        CurrentLoanCount = loanCounts.Current;
        NewLoanCount = loanCounts.New;
    }

    /// <summary>How many loans there are today, every kind of loan counted.</summary>
    [JsonPropertyName("currentLoanCount")]
    public required int CurrentLoanCount { get; init; }

    /// <summary>
    /// How many loans there are after the refinancing: the loans that stay, plus the new loan when any loan moves,
    /// so currentLoanCount when none moves.
    /// </summary>
    [JsonPropertyName("newLoanCount")]
    public required int NewLoanCount { get; init; }
}

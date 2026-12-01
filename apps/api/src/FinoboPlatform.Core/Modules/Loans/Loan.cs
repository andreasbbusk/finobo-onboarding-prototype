using FinoboPlatform.Core.Modules.Loans.Interfaces;

namespace FinoboPlatform.Core.Modules.Loans;

// Named properties: with several string and two decimal members, a positional record would compile
// with Category and RateType, or InterestRate and RemainingDebt, transposed.
/// <summary>One live <c>platform.loan</c> row of the caller's, with its mortgage detail.</summary>
public sealed record Loan : ILoanTerms
{
    /// <summary>The <c>platform.loan</c> row's id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The property it is secured on, where onboarding recorded one.</summary>
    public required Guid? PropertyId { get; init; }

    /// <summary>What it is. No CHECK constraint, so it is carried as stored.</summary>
    public required string? Category { get; init; }

    /// <summary>Fixed or variable, where the caller knew.</summary>
    public required string? RateType { get; init; }

    /// <summary>Percent per year, never a fraction.</summary>
    public required decimal? InterestRate { get; init; }

    /// <summary>Whole years left, where the caller knew.</summary>
    public required int? RemainingTermYears { get; init; }

    /// <summary>Kroner still owed, or null where nobody recorded any.</summary>
    public required decimal? RemainingDebt { get; init; }

    /// <summary>Amortising or interest-only, where the caller knew.</summary>
    public required string? Repayment { get; init; }

    /// <summary>Whatever they typed about it.</summary>
    public required string? Note { get; init; }

    /// <summary>The F-number or product name, for a variable mortgage.</summary>
    public required string? VariableSubtype { get; init; }

    /// <summary>Their own words, where the subtype is <c>OTHER</c>.</summary>
    public required string? OtherVariableRateType { get; init; }

    /// <summary>Next refinancing, or null for a loan with no <c>mortgage_loan</c> row.</summary>
    public required DateOnly? RefinancingDate { get; init; }

    // The row's stored payment is not read back, so a stored loan is priced from its terms.
    /// <inheritdoc/>
    decimal? ILoanTerms.MonthlyPayment => null;
}

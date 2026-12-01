using FinoboPlatform.Core.Modules.Loans.Interfaces;

namespace FinoboPlatform.Core.Modules.Onboarding.Registration;

/// <summary>One loan the caller already holds.</summary>
/// <param name="Id">The id the row is written under, and the one the calculator run references.</param>
/// <param name="Category">Who lent the money, in a wire spelling such as <c>realkredit</c>.</param>
/// <param name="RemainingDebt">Outstanding principal in kroner.</param>
/// <param name="InterestRate">Annual rate in percent, never a fraction.</param>
/// <param name="RemainingTermYears">Whole years left, derived from the payment where one is stated; null where it never repays the loan.</param>
/// <param name="RateType">Fixed or variable, where the caller knew.</param>
/// <param name="Repayment">Amortising or interest-only, where the caller knew.</param>
/// <param name="Note">Whatever they typed about it.</param>
/// <param name="VariableSubtype">The F-number or product name, for a variable mortgage.</param>
/// <param name="OtherVariableRateType">Their own words, where the subtype is <c>OTHER</c>.</param>
/// <param name="RefinancingDate">Next refinancing, as a calendar date.</param>
public sealed record OnboardingLoan(
    Guid Id,
    string Category,
    decimal RemainingDebt,
    decimal InterestRate,
    int? RemainingTermYears,
    string? RateType,
    string? Repayment,
    string? Note,
    string? VariableSubtype,
    string? OtherVariableRateType,
    DateOnly? RefinancingDate) : ILoanTerms
{
    /// <summary>What the loan costs each month today: as the customer stated it, or in whole kroner as a calculation priced it.</summary>
    public decimal? MonthlyPayment { get; init; }

    // Explicit, as the interface's figures are nullable where a submitted loan always carries them.
    /// <inheritdoc/>
    decimal? ILoanTerms.InterestRate => InterestRate;

    /// <inheritdoc/>
    decimal? ILoanTerms.RemainingDebt => RemainingDebt;
}

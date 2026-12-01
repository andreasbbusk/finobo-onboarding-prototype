using System.Collections.Frozen;
using System.ComponentModel.DataAnnotations;
using FinoboPlatform.Api.Modules.Onboarding.Requests;
using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Api.Modules.Onboarding;

/// <summary>How many loans, in all and of each category, every request carrying loans may hold.</summary>
internal static class LoanFieldRules
{
    /// <summary>Fewest loans a request may carry.</summary>
    internal const int MinLoans = 1;

    // HubSpot's lead has three mortgage slots and two for every other category, so a case it cannot hold is refused.
    private const int MaxMortgageLoans = 3;
    private const int MaxBankLoans = 2;
    private const int MaxCarLoans = 2;
    private const int MaxConsumerLoans = 2;
    private const int MaxStudentLoans = 2;
    private const int MaxFamilyLoans = 2;

    /// <summary>Most loans a request may carry: every category at its limit.</summary>
    internal const int MaxLoans =
        MaxMortgageLoans + MaxBankLoans + MaxCarLoans + MaxConsumerLoans + MaxStudentLoans + MaxFamilyLoans;

    /// <summary>Most loans of each category a request may carry, keyed by the category's wire value.</summary>
    internal static readonly IReadOnlyDictionary<string, int> MaxLoansByCategory = new Dictionary<string, int>
    {
        [LoanCategories.Mortgage] = MaxMortgageLoans,
        [LoanCategories.BankLoan] = MaxBankLoans,
        [LoanCategories.CarLoan] = MaxCarLoans,
        [LoanCategories.ConsumerLoan] = MaxConsumerLoans,
        [LoanCategories.StudentLoan] = MaxStudentLoans,
        [LoanCategories.FamilyLoan] = MaxFamilyLoans,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Refuses each category <paramref name="loans"/> holds more of than its limit.</summary>
    /// <param name="member">The key <c>[MaxLength]</c> reports under, so every refusal of the loans arrives under one key.</param>
    internal static IEnumerable<ValidationResult> ValidatePerCategory(IReadOnlyList<LoanInput> loans, string member) =>
        loans.CountBy(loan => loan.Category)
            .Where(categoryCount => categoryCount.Value > MaxLoansByCategory[categoryCount.Key])
            .Select(categoryCount => new ValidationResult(
                $"loans takes at most {MaxLoansByCategory[categoryCount.Key]} {categoryCount.Key} loans", [member]));
}

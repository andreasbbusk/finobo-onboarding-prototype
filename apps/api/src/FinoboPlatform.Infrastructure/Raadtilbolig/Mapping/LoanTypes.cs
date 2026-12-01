using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

/// <summary>The two loan types the provider registers that our loan categories cover.</summary>
internal static class LoanTypes
{
    /// <summary>A mortgage-credit loan.</summary>
    internal const string Mortgage = "Realkredit lån";

    /// <summary>A bank loan.</summary>
    internal const string BankLoan = "Bank lån";

    /// <summary>Our <see cref="LoanCategories"/> value for a provider loan type.</summary>
    /// <returns>The category, or <c>null</c> for any other loan type.</returns>
    internal static string? Category(string? loanType) => loanType switch
    {
        Mortgage => LoanCategories.Mortgage,
        BankLoan => LoanCategories.BankLoan,
        _ => null,
    };
}

using FinoboPlatform.Core.Modules.Loans;
using Xunit;

namespace FinoboPlatform.ContractTests.Support;

/// <summary>Loan lists by category, and whether every route that takes loans accepts each.</summary>
internal static class LoanLimitCases
{
    // Written out rather than read from the API, so a changed limit fails here.
    private static readonly Dictionary<string, int> Limits = new()
    {
        [LoanCategories.Mortgage] = 3,
        [LoanCategories.BankLoan] = 2,
        [LoanCategories.CarLoan] = 2,
        [LoanCategories.ConsumerLoan] = 2,
        [LoanCategories.StudentLoan] = 2,
        [LoanCategories.FamilyLoan] = 2,
    };

    /// <summary>No loans, each category at its limit and one over it, and every category at its limit at once.</summary>
    public static TheoryData<string[], bool> CategoryListsAndAcceptance
    {
        get
        {
            var cases = new TheoryData<string[], bool> { { [], false } };

            // The wire's kinds rather than the limits' keys, so a kind without a limit fails here.
            foreach (var category in WireLoanKinds.Categories)
            {
                cases.Add(Repeat(category, Limits[category]), true);
                cases.Add(Repeat(category, Limits[category] + 1), false);
            }

            cases.Add([.. WireLoanKinds.Categories.SelectMany(category => Repeat(category, Limits[category]))], true);

            return cases;
        }
    }

    private static string[] Repeat(string category, int count) => [.. Enumerable.Repeat(category, count)];
}

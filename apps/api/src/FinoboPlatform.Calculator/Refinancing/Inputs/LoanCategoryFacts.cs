namespace FinoboPlatform.Calculator.Refinancing.Inputs;

// No discard arms, so a new category fails the build here until each fact is decided for it.
/// <summary>What a loan's category decides about it, each fact as one exhaustive switch.</summary>
public static class LoanCategoryFacts
{
    private static readonly (RateType RateType, Repayment Repayment) VariableAmortising =
        (RateType.Variable, Repayment.Amortising);

    /// <summary>
    /// The rate type and repayment every loan of the category is priced with, or null where each loan's own decide.
    /// </summary>
    // Only a loan on the home is priced by its own rate type and repayment; the others as a variable-rate annuity.
    public static (RateType RateType, Repayment Repayment)? RateTermsOf(LoanCategory category) =>
        category switch
        {
            LoanCategory.Mortgage => null,
            LoanCategory.BankLoan => null,
            LoanCategory.CarLoan => VariableAmortising,
            LoanCategory.ConsumerLoan => VariableAmortising,
            LoanCategory.StudentLoan => VariableAmortising,
            LoanCategory.FamilyLoan => VariableAmortising,
            LoanCategory.OtherLoan => VariableAmortising,
        };

    /// <summary>Whether bonds stand behind the loan at a fixed rate, so it is bought back at its bond price.</summary>
    public static bool IsBoughtBack(ExistingLoan loan)
    {
        ArgumentNullException.ThrowIfNull(loan);

        // A variable-rate mortgage is taken at par, and no other category has bonds behind it.
        return loan.LoanCategory switch
        {
            LoanCategory.Mortgage => loan.RateType switch
            {
                RateType.Fixed => true,
                RateType.Variable => false,
            },
            LoanCategory.BankLoan => false,
            LoanCategory.CarLoan => false,
            LoanCategory.ConsumerLoan => false,
            LoanCategory.StudentLoan => false,
            LoanCategory.FamilyLoan => false,
            LoanCategory.OtherLoan => false,
        };
    }

    /// <summary>Whether the loan is secured on the property, so it lowers the free equity while it stays.</summary>
    public static bool IsSecuredOnProperty(ExistingLoan loan)
    {
        ArgumentNullException.ThrowIfNull(loan);

        return loan.LoanCategory switch
        {
            LoanCategory.Mortgage => true,
            LoanCategory.BankLoan => true,
            LoanCategory.CarLoan => false,
            LoanCategory.ConsumerLoan => false,
            LoanCategory.StudentLoan => false,
            LoanCategory.FamilyLoan => false,
            LoanCategory.OtherLoan => false,
        };
    }

    /// <summary>Whether the loan takes room under the lending limit while it stays.</summary>
    public static bool UsesLendingRoom(ExistingLoan loan)
    {
        ArgumentNullException.ThrowIfNull(loan);

        // The lending limit is the mortgage institute's, so only mortgage credit counts against it.
        return loan.LoanCategory switch
        {
            LoanCategory.Mortgage => true,
            LoanCategory.BankLoan => false,
            LoanCategory.CarLoan => false,
            LoanCategory.ConsumerLoan => false,
            LoanCategory.StudentLoan => false,
            LoanCategory.FamilyLoan => false,
            LoanCategory.OtherLoan => false,
        };
    }
}

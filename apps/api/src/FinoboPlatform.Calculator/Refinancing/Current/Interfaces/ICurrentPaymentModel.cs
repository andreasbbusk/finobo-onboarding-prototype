using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Calculator.Refinancing.Current.Interfaces;

/// <summary>Decides what each existing loan costs the customer each month today.</summary>
public interface ICurrentPaymentModel
{
    // The whole list, because per-loan data such as rate resets can only be matched to a loan by position.
    /// <summary>One monthly payment per loan, unrounded, in the order the loans were given.</summary>
    IReadOnlyList<decimal> MonthlyPayments(IReadOnlyList<ExistingLoan> loans);
}

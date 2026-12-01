using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Calculator.Refinancing.Conversion.Interfaces;

/// <summary>Decides what the existing loans' debt becomes when they are moved into one new loan.</summary>
public interface IDebtConversion
{
    /// <summary>The debt each loan converts to if moved, and the price the moved debts are taken at together.</summary>
    DebtConversionOutcome Convert(IReadOnlyList<ExistingLoan> loans, MarketAssumptions market);
}

using FinoboPlatform.Calculator.Refinancing.Conversion;
using FinoboPlatform.Calculator.Refinancing.Current;
using FinoboPlatform.Calculator.Refinancing.Equity;
using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Calculator.Refinancing.Profiles;

/// <summary>What every profile is worked out from: the loans, their cost today and converted, the property, the market.</summary>
/// <param name="Loans">The loans in the order they were given.</param>
public sealed record ProfileBasis(
    IReadOnlyList<ExistingLoan> Loans,
    CurrentPosition Current,
    DebtConversionOutcome Conversion,
    PropertyPosition Property,
    MarketAssumptions Market);

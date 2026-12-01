using FinoboPlatform.Calculator.Arithmetic;

namespace FinoboPlatform.Calculator.Refinancing.Equity;

/// <summary>What the customer owns of the property once a profile's plan is carried out.</summary>
/// <param name="FreeEquity">
/// The uplifted value less the new debt and the debt on the property that stays, never negative, unrounded.
/// </param>
/// <param name="LoanToValue">
/// The new debt and the debt on the property that stays, over the uplifted value, unrounded; 0 with no value.
/// </param>
public sealed record EquityPosition(decimal FreeEquity, decimal LoanToValue)
{
    /// <summary>The equity after a new loan of <paramref name="newDebt"/> beside the loans that stay.</summary>
    /// <param name="stayingSecuredDebt">What the staying loans secured on the property still owe, in kroner.</param>
    public static EquityPosition Of(PropertyPosition property, decimal newDebt, decimal stayingSecuredDebt)
    {
        ArgumentNullException.ThrowIfNull(property);

        var upliftedValue = property.UpliftedValue;
        var debtOnProperty = newDebt + stayingSecuredDebt;

        return new EquityPosition(
            NonNegative.Difference(upliftedValue, debtOnProperty),
            Arithmetic.LoanToValue.Of(debtOnProperty, upliftedValue) ?? 0m);
    }
}

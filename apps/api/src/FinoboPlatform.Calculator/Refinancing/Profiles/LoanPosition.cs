using FinoboPlatform.Calculator.Arithmetic;

namespace FinoboPlatform.Calculator.Refinancing.Profiles;

/// <summary>One loan's payment today against what its share of a profile's new loan would pay.</summary>
/// <param name="CurrentMonthlyPayment">What the loan costs each month today, unrounded.</param>
/// <param name="NewMonthlyPayment">
/// The profile's first monthly payment on the loan's share of the new principal: its converted debt at the
/// consolidation price, unrounded.
/// </param>
public sealed record LoanPosition(decimal CurrentMonthlyPayment, decimal NewMonthlyPayment)
{
    /// <summary>What moving the loan saves each month in the profile, unrounded; negative where it would cost more.</summary>
    public decimal MonthlySavingIfMoved => CurrentMonthlyPayment - NewMonthlyPayment;

    /// <summary>What the loan costs each month today, in the whole kroner the customer is shown.</summary>
    public decimal ShownCurrentMonthlyPayment => DisplayRounding.Nearest(CurrentMonthlyPayment);

    /// <summary>The profile's first monthly payment on the loan, in the whole kroner the customer is shown.</summary>
    public decimal ShownNewMonthlyPayment => DisplayRounding.Nearest(NewMonthlyPayment);
}

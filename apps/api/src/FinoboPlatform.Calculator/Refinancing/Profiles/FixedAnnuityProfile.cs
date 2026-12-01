using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles.Interfaces;

namespace FinoboPlatform.Calculator.Refinancing.Profiles;

/// <summary>A 30-year annuity at a fixed rate, repaid from the first month.</summary>
/// <param name="ratePercent">The yearly fixed rate in percent, so 4 means 4 %.</param>
/// <exception cref="ArgumentOutOfRangeException">The rate lies outside 0 to 100 percent.</exception>
public sealed class FixedAnnuityProfile(decimal ratePercent) : ILoanProfile
{
    private readonly decimal _ratePercent = InputRange.Percentage(ratePercent);

    /// <inheritdoc/>
    public RiskProfile Risk => RiskProfile.Low;

    /// <inheritdoc/>
    public PaymentSchedule Schedule(decimal principal, MarketAssumptions market) =>
        PaymentSchedule.Annuity(principal, _ratePercent, NewLoanTerm.Years);
}

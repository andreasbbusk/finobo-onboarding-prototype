using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Profiles.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>A profile unlike the default: a 5-year annuity at the benchmark rate.</summary>
internal sealed class FiveYearAnnuityProfile(RiskProfile risk) : ILoanProfile
{
    private const int TotalYears = 5;

    /// <inheritdoc/>
    public RiskProfile Risk => risk;

    /// <inheritdoc/>
    public PaymentSchedule Schedule(decimal principal, MarketAssumptions market) =>
        PaymentSchedule.Annuity(principal, market.BenchmarkRatePercent, TotalYears);
}

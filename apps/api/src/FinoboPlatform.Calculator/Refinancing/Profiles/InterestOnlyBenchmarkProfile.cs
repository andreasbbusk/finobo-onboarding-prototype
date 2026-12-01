using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles.Interfaces;

namespace FinoboPlatform.Calculator.Refinancing.Profiles;

/// <summary>A 30-year loan at the benchmark rate that repays nothing for its first 10 years.</summary>
public sealed class InterestOnlyBenchmarkProfile : ILoanProfile
{
    /// <summary>The years at the start that repay nothing.</summary>
    public const int InterestOnlyYears = 10;

    /// <inheritdoc/>
    public RiskProfile Risk => RiskProfile.High;

    /// <inheritdoc/>
    public PaymentSchedule Schedule(decimal principal, MarketAssumptions market) =>
        new(principal, market.BenchmarkRatePercent, NewLoanTerm.Years, InterestOnlyYears);
}

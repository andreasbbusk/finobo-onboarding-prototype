using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Calculator.Refinancing.Profiles.Interfaces;

/// <summary>A new loan the customer could move their debt to.</summary>
public interface ILoanProfile
{
    /// <summary>How much rate risk the loan leaves with the customer.</summary>
    RiskProfile Risk { get; }

    /// <summary>The loan's schedule for a principal of <paramref name="principal"/> kroner in this market.</summary>
    PaymentSchedule Schedule(decimal principal, MarketAssumptions market);
}

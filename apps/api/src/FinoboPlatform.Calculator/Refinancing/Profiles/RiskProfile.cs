namespace FinoboPlatform.Calculator.Refinancing.Profiles;

/// <summary>How much rate risk a new loan leaves with the customer.</summary>
public enum RiskProfile
{
    /// <summary>A variable rate and years with no repayment.</summary>
    High,

    /// <summary>A fixed rate, repaid from the start.</summary>
    Low,
}

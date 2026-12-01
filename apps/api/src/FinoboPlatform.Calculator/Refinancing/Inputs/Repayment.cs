namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>Whether a loan repays its principal now or pays only its interest.</summary>
public enum Repayment
{
    /// <summary>Equal monthly payments that repay the principal over the remaining term.</summary>
    Amortising,

    /// <summary>Interest only, with nothing repaid (afdragsfri).</summary>
    InterestOnly,
}

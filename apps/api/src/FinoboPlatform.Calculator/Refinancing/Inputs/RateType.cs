namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>Whether a loan's rate is fixed for its term or reset along the way.</summary>
public enum RateType
{
    /// <summary>The rate holds for the whole term.</summary>
    Fixed,

    /// <summary>The rate is reset along the way.</summary>
    Variable,
}

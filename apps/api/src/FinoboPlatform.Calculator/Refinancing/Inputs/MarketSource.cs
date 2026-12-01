namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>Where a calculation's market rate came from.</summary>
public enum MarketSource
{
    /// <summary>Live quotes from Raadtilbolig.</summary>
    Raadtilbolig,

    /// <summary>The platform's configured rate.</summary>
    Configured,
}

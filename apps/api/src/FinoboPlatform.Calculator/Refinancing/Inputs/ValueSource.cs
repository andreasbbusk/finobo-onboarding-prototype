namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>Where a property's value came from.</summary>
public enum ValueSource
{
    /// <summary>An automated valuation model's estimate.</summary>
    Avm,

    /// <summary>The price of the last free-market sale.</summary>
    LastSale,

    /// <summary>The public property valuation.</summary>
    PublicValuation,

    /// <summary>A value the user entered.</summary>
    UserInput,
}

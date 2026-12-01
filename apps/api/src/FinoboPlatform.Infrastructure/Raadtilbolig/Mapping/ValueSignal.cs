namespace FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

/// <summary>Which rung of the value ladder an estimated value came from.</summary>
internal enum ValueSignal
{
    /// <summary>The provider's automated valuation model.</summary>
    Avm,

    /// <summary>What the property last sold for on the open market.</summary>
    LastSale,

    /// <summary>The public property valuation.</summary>
    Vur,
}

namespace FinoboPlatform.Core.Modules.Address.Enrichment;

/// <summary>Which rung of the provider's value ladder an estimated value came from.</summary>
public static class PropertyValueSignals
{
    /// <summary>The provider's automated valuation model.</summary>
    public const string Avm = "avm";

    /// <summary>What the property last sold for on the open market.</summary>
    public const string LastSale = "last_sale";

    /// <summary>The public property valuation.</summary>
    public const string PublicValuation = "public_valuation";

    /// <summary>Every signal, in contract order.</summary>
    public static IReadOnlyList<string> All { get; } = [Avm, LastSale, PublicValuation];
}

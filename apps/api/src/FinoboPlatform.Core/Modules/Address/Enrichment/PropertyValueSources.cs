namespace FinoboPlatform.Core.Modules.Address.Enrichment;

/// <summary>Whether an estimated property value is the enrichment's or the customer's correction of it.</summary>
public static class PropertyValueSources
{
    /// <summary>The server's own enrichment, which <see cref="PropertyValueSignals"/> says more about.</summary>
    public const string Raadtilbolig = "raadtilbolig";

    /// <summary>A correction the customer typed on the confirm step.</summary>
    public const string UserInput = "user_input";

    /// <summary>Both values, in contract order.</summary>
    public static IReadOnlyList<string> All { get; } = [Raadtilbolig, UserInput];
}

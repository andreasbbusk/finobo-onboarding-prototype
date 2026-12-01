namespace FinoboPlatform.Calculator.Refinancing;

/// <summary>A result a module adds beside the base calculation, one case per module.</summary>
public abstract record RefinancingSection
{
    // Only the engine adds cases, so a consumer can map every section it is given.
    private protected RefinancingSection()
    {
    }
}

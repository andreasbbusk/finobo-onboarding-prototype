namespace FinoboPlatform.Core.Modules.Address.Provider;

/// <summary>Why the provider answered with no property for an address, for the log line that counts misses.</summary>
/// <param name="IsUnresolved">True where it knows properties at the address but could not tie it to one, false where it knows none.</param>
public sealed record AddressProviderMiss(bool IsUnresolved)
{
    /// <summary>The provider knows no property at the address, and names none.</summary>
    public static AddressProviderMiss NoKnownProperty { get; } = new(IsUnresolved: false);

    /// <summary>The types this build knows among the properties it named instead, in its order.</summary>
    public IReadOnlyList<string> CandidateTypes { get; init; } = [];
}

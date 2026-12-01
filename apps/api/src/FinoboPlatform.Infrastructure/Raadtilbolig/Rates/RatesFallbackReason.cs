using FinoboPlatform.Core.Modules.Address.Provider;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Rates;

/// <summary>The reason codes the warning carries when the configured rate replaces Raadtilbolig's.</summary>
internal static class RatesFallbackReason
{
    /// <summary>No quote in the variable set is usable.</summary>
    internal const string NoUsableVariableQuote = "no_usable_variable_quote";

    /// <summary>The cheapest all-in rate is one the engine refuses.</summary>
    internal const string RateOutOfRange = "rate_out_of_range";

    /// <summary>The budget for the quote ran out, spelled as a transport timeout is.</summary>
    internal static string Timeout { get; } = Refused(AddressProviderFailureKind.Timeout);

    /// <summary>A refused call, spelled as its failure kind.</summary>
    internal static string Refused(AddressProviderFailureKind kind) => AddressProviderFailureKinds.WireValue(kind);
}

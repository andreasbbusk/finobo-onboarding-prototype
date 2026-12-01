using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Core.Modules.Address.Search;

namespace FinoboPlatform.Core.Modules.Address.Interfaces;

/// <summary>
/// Address autocomplete and property enrichment, behind a port <c>Core</c> owns. It never
/// throws for a provider failure — every one comes back as an <see cref="AddressProviderFailure"/>.
/// </summary>
public interface IAddressProvider
{
    /// <summary>Autocomplete matches for what the caller has typed so far.</summary>
    /// <returns>An empty list where the provider answered and knows no address like that.</returns>
    Task<AddressProviderResult<IReadOnlyList<AddressSuggestion>>> SearchAsync(
        string query,
        CancellationToken cancellationToken);

    /// <summary>Everything the provider knows about one address slug.</summary>
    Task<AddressProviderResult<EnrichedProperty>> FindPropertyAsync(
        string slug,
        CancellationToken cancellationToken);

    /// <summary>The property as far as the customer's pick describes it: the address and nothing else.</summary>
    /// <param name="displayLabel">The suggestion's label, read before the slug.</param>
    /// <returns><see langword="null"/> where neither reads as an address the contract takes.</returns>
    EnrichedProperty? FallbackProperty(string slug, string? displayLabel);

    /// <summary>Whether the provider would take this query without refusing it.</summary>
    bool AcceptsQuery(string query);

    /// <summary>Whether the slug is one the provider could have issued.</summary>
    bool AcceptsSlug(string slug);
}

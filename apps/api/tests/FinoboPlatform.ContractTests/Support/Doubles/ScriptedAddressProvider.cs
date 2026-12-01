using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Core.Modules.Address.Search;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Stands in for Raadtilbolig at the port, keeping what it was asked, and reads a pick and judges input as the real adapter does;
/// <c>RaadtilboligClientTests</c> covers the socket.
/// </summary>
internal sealed class ScriptedAddressProvider : IAddressProvider
{
    private readonly List<string> _searched = [];

    private readonly List<string> _looked = [];

    /// <summary>What every search answers with.</summary>
    internal AddressProviderResult<IReadOnlyList<AddressSuggestion>> Suggestions { get; set; } =
        AddressProviderResults.Found<IReadOnlyList<AddressSuggestion>>([AddressSamples.Suggestion]);

    /// <summary>What every property lookup answers with.</summary>
    internal AddressProviderResult<EnrichedProperty> Property { get; set; } =
        AddressProviderResults.Found(AddressSamples.Property);

    /// <summary>How long every property lookup waits on its token before it answers.</summary>
    internal TimeSpan Stall { get; set; }

    /// <summary>The queries the endpoint passed through, in order.</summary>
    internal IReadOnlyList<string> Searched => _searched;

    /// <summary>The slugs the endpoint passed through, in order.</summary>
    internal IReadOnlyList<string> LookedUp => _looked;

    public Task<AddressProviderResult<IReadOnlyList<AddressSuggestion>>> SearchAsync(
        string query,
        CancellationToken cancellationToken)
    {
        _searched.Add(query);

        return Task.FromResult(Suggestions);
    }

    public async Task<AddressProviderResult<EnrichedProperty>> FindPropertyAsync(
        string slug,
        CancellationToken cancellationToken)
    {
        _looked.Add(slug);
        await Task.Delay(Stall, cancellationToken);

        return Property;
    }

    public EnrichedProperty? FallbackProperty(string slug, string? displayLabel) =>
        RaadtilboligMapper.ToFallbackProperty(slug, displayLabel);

    public bool AcceptsQuery(string query) => RaadtilboligInput.AcceptsQuery(query);

    public bool AcceptsSlug(string slug) => RaadtilboligInput.AcceptsSlug(slug);
}

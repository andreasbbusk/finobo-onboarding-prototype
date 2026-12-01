using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Core.Modules.Address.Search;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>An address provider a test scripts, and counts the calls to.</summary>
internal sealed class ScriptedAddressProvider : IAddressProvider
{
    private readonly List<string> _searched = [];

    private readonly List<string> _looked = [];

    /// <summary>What every search answers with.</summary>
    internal AddressProviderResult<IReadOnlyList<AddressSuggestion>> Suggestions { get; set; } =
        AddressProviderResults.Found<IReadOnlyList<AddressSuggestion>>([]);

    /// <summary>What every property lookup answers with.</summary>
    internal AddressProviderResult<EnrichedProperty> Property { get; set; } =
        AddressProviderResults.Found(AddressFixtures.Property());

    /// <summary>The queries the service passed through, in order.</summary>
    internal IReadOnlyList<string> Searched => _searched;

    /// <summary>The slugs the service passed through, in order.</summary>
    internal IReadOnlyList<string> LookedUp => _looked;

    /// <summary>Records the query and answers with <see cref="Suggestions"/>.</summary>
    public Task<AddressProviderResult<IReadOnlyList<AddressSuggestion>>> SearchAsync(
        string query,
        CancellationToken cancellationToken)
    {
        _searched.Add(query);

        return Task.FromResult(Suggestions);
    }

    /// <summary>Records the slug and answers with <see cref="Property"/>.</summary>
    public Task<AddressProviderResult<EnrichedProperty>> FindPropertyAsync(
        string slug,
        CancellationToken cancellationToken)
    {
        _looked.Add(slug);

        return Task.FromResult(Property);
    }

    /// <summary>The real adapter's reading of the pick, which is pure text.</summary>
    public EnrichedProperty? FallbackProperty(string slug, string? displayLabel) =>
        RaadtilboligMapper.ToFallbackProperty(slug, displayLabel);

    /// <summary>The real adapter's rule, which is pure text.</summary>
    public bool AcceptsQuery(string query) => RaadtilboligInput.AcceptsQuery(query);

    /// <summary>The real adapter's rule, which is pure text.</summary>
    public bool AcceptsSlug(string slug) => RaadtilboligInput.AcceptsSlug(slug);
}

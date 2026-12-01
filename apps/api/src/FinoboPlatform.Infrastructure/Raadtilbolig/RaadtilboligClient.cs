using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Core.Modules.Address.Search;
using FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;
using FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Raadtilbolig;

/// <summary>
/// Raadtilbolig's autocomplete and property calls. Every failure leaves as an
/// <see cref="AddressProviderFailure"/> and is logged here with the status and the query or slug the call is for.
/// </summary>
internal sealed partial class RaadtilboligClient(
    RaadtilboligTransport transport,
    ILogger<RaadtilboligClient> logger) : IAddressProvider
{
    /// <summary>Autocompletes an address query.</summary>
    public Task<AddressProviderResult<IReadOnlyList<AddressSuggestion>>> SearchAsync(
        string query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return AttemptAsync(
            AddressOperation.Search,
            query,
            async token =>
            {
                var rows = await transport
                    .GetAsync<IReadOnlyList<AutocompleteQueryV3>>(
                        RaadtilboligOptions.AutocompletePath, query, "query", token);

                return AddressProviderResults.Found(SuggestionsOf(rows, query));
            },
            cancellationToken);
    }

    /// <summary>Enriches the property a suggestion's slug names.</summary>
    public Task<AddressProviderResult<EnrichedProperty>> FindPropertyAsync(
        string slug,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slug);

        return AttemptAsync(
            AddressOperation.Enrich,
            slug,
            async token =>
            {
                var answer = await transport
                    .GetAsync<HousingResponseV3>(RaadtilboligOptions.HousingPath, slug, "slug", token);

                return answer is null
                    ? AddressProviderResults.Missing<EnrichedProperty>(AddressProviderMiss.NoKnownProperty)
                    : PropertyOf(answer);
            },
            cancellationToken);
    }

    /// <summary>Reads the customer's pick the way a suggestion was written: the label, or else the slug.</summary>
    public EnrichedProperty? FallbackProperty(string slug, string? displayLabel) =>
        RaadtilboligMapper.ToFallbackProperty(slug, displayLabel);

    /// <summary>Letters, digits, whitespace and address punctuation, up to 200 characters.</summary>
    public bool AcceptsQuery(string query) => RaadtilboligInput.AcceptsQuery(query);

    /// <summary>Lowercase a-z, digits and hyphens, up to 200 characters.</summary>
    public bool AcceptsSlug(string slug) => RaadtilboligInput.AcceptsSlug(slug);

    /// <summary>Runs one call, turning the transport's one exception into a value.</summary>
    /// <param name="queryOrSlug">The query or slug the call is for.</param>
    /// <returns>The call's own result, or the failure it was reported as.</returns>
    private async Task<AddressProviderResult<TValue>> AttemptAsync<TValue>(
        AddressOperation operation,
        string queryOrSlug,
        Func<CancellationToken, Task<AddressProviderResult<TValue>>> call,
        CancellationToken cancellationToken)
        where TValue : class
    {
        try
        {
            return await call(cancellationToken);
        }
        catch (RaadtilboligException refused)
        {
            return Report<TValue>(operation, queryOrSlug, refused.Failure);
        }
    }

    private AddressProviderResult<TValue> Report<TValue>(
        AddressOperation operation,
        string queryOrSlug,
        AddressProviderFailure failure)
        where TValue : class
    {
        LogRefused(
            operation,
            queryOrSlug,
            AddressProviderFailureKinds.WireValue(failure.Kind),
            failure.Status,
            failure.Issues is { Count: > 0 } issues ? string.Join(", ", issues) : null);

        return AddressProviderResults.Failed<TValue>(failure);
    }

    // Every error code is read alike: the provider says data is missing, so the answer is never whole.
    private AddressProviderResult<EnrichedProperty> PropertyOf(HousingResponseV3 answer)
    {
        if (answer.Error is { } error)
        {
            LogIncomplete(error.Code);
        }

        if (RaadtilboligMapper.ToEnrichedProperty(answer) is not { } property)
        {
            return AddressProviderResults.Missing<EnrichedProperty>(RaadtilboligMapper.ToMiss(answer));
        }

        return answer.Error is null
            ? AddressProviderResults.Found(property)
            : AddressProviderResults.Partial(property);
    }

    // Null rows are no failure: an unknown query is a 404, not an empty array. A row the mapper cannot
    // use is dropped as a match with no address.
    private static IReadOnlyList<AddressSuggestion> SuggestionsOf(
        IReadOnlyList<AutocompleteQueryV3>? rows,
        string query) =>
        rows is null
            ? []
            : [.. rows.Select(row => RaadtilboligMapper.ToSuggestion(row, query)).OfType<AddressSuggestion>()];

    // A home address, logged only on failure since nothing else recreates the call. Not named Address, which the
    // scrubber filters, and last, since the scrubber filters a breadcrumb from a glued & to its end.
    [LoggerMessage(
        EventId = 22,
        Level = LogLevel.Error,
        Message = "Raadtilbolig refused an address {Operation} call {Kind} {Status} {Issues} for {QueryOrSlug}")]
    private partial void LogRefused(AddressOperation operation, string queryOrSlug, string kind, int? status, string? issues);

    // A warning and never an Issue: an outage at the provider's source is not ours to act on. The code only,
    // as the message is provider text, and not named Code, which the Sentry scrubber filters.
    [LoggerMessage(
        EventId = 29,
        Level = LogLevel.Warning,
        Message = "Raadtilbolig answered a property lookup with data missing {ProviderErrorCode}")]
    private partial void LogIncomplete(string? providerErrorCode);
}

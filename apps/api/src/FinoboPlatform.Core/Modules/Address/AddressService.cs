using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Core.Modules.Address.Search;
using FinoboPlatform.Core.Telemetry.Interfaces;

namespace FinoboPlatform.Core.Modules.Address;

/// <summary>The address module's application service: autocomplete, and cached enrichment.</summary>
public sealed class AddressService(
    IAddressProvider provider,
    IEnrichmentCache cache,
    TimeProvider clock,
    IIssueReporter issues)
{
    private const string EnrichFailedIssue =
        "Our Raadtilbolig property lookup was refused, unreadable or not configured, so the customer's picked address was used alone";

    /// <summary>
    /// How long a stored enrichment stays good: 30 days, set by the registered loans the row carries,
    /// rather than a calendar month, so the lifetime does not depend on which month the row was written in.
    /// </summary>
    public static TimeSpan CacheLifetime { get; } = TimeSpan.FromDays(30);

    /// <summary>Autocomplete matches for a partial address.</summary>
    /// <exception cref="BadRequestException">The provider would refuse the query.</exception>
    /// <exception cref="BadGatewayException">The provider did not answer.</exception>
    public async Task<IReadOnlyList<AddressSuggestion>> SearchAsync(
        string query,
        CancellationToken cancellationToken)
    {
        // The provider's refusal would read as an outage, so the query is refused here first.
        if (!provider.AcceptsQuery(query))
        {
            throw new BadRequestException(AddressMessages.QueryNotSearchable);
        }

        var found = await provider.SearchAsync(query, cancellationToken);

        // Search has no missing state — the provider answers an unknown query with an
        // empty list — so a null value here is the failure branch, not a 404.
        return found.Value ?? throw BadGatewayFor(AddressMessages.SearchFailed, found.Failure);
    }

    /// <summary>
    /// Everything known about one address slug, from the cache or else the provider. Where the provider fails
    /// or has no such property, only the address, read from the label or else the slug, and the reason.
    /// </summary>
    /// <param name="displayLabel">The label of the suggestion the customer picked, if the client sent it.</param>
    /// <exception cref="BadRequestException">The slug was blank, or is not one the provider could have issued.</exception>
    /// <exception cref="BadGatewayException">The provider did not answer, and neither label nor slug reads as an address.</exception>
    /// <exception cref="NotFoundException">The provider has no such property, and neither label nor slug reads as an address.</exception>
    public async Task<PropertyEnrichment> EnrichAsync(
        string slug,
        string? displayLabel,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slug);

        // The contract has no .trim(), so trimming earlier in the DTO would surface the generic
        // validation envelope instead of this message.
        var trimmedSlug = slug.Trim();
        if (trimmedSlug.Length == 0)
        {
            throw new BadRequestException(AddressMessages.SlugRequired);
        }

        // A slug the provider could not have issued is forged, and its refusal would read as an outage.
        if (!provider.AcceptsSlug(trimmedSlug))
        {
            throw new BadRequestException(AddressMessages.SlugMalformed);
        }

        var cached = await cache.FindAsync(trimmedSlug, cancellationToken);
        if (cached is not null)
        {
            return new PropertyEnrichment(cached);
        }

        var found = await provider.FindPropertyAsync(trimmedSlug, cancellationToken);
        if (found.Value is not { } property)
        {
            return Fallback(trimmedSlug, displayLabel, found);
        }

        // A partial answer is not stored, so the missing part comes back as soon as the provider has it again.
        if (found.IsComplete)
        {
            await cache
                .StoreAsync(trimmedSlug, property, clock.GetUtcNow() + CacheLifetime, cancellationToken);
        }

        return new PropertyEnrichment(property);
    }

    // Never stored: a cached fallback would hide the provider's answer for the row's whole lifetime.
    private PropertyEnrichment Fallback(string slug, string? displayLabel, AddressProviderResult<EnrichedProperty> found)
    {
        var failure = found.Failure;

        if (provider.FallbackProperty(slug, displayLabel) is not { } fallback)
        {
            throw failure is null
                ? new NotFoundException(AddressMessages.PropertyNotFound)
                : BadGatewayFor(AddressMessages.EnrichFailed, failure);
        }

        // A miss is the provider's own answer, and its outage is not ours to fix; only our own failure is an Issue.
        if (failure is { IsOutage: false })
        {
            issues.CaptureError(
                EnrichFailedIssue,
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["kind"] = AddressProviderFailureKinds.WireValue(failure.Kind),
                    ["status"] = failure.Status,
                    // Nothing else recreates the call; an error event may keep an address.
                    ["slug"] = slug,
                });
        }

        return new PropertyEnrichment(fallback) { ProviderFailed = failure is not null, Miss = found.Miss };
    }

    private static BadGatewayException BadGatewayFor(string message, AddressProviderFailure? failure) =>
        new(message, failure?.Cause) { IsProviderOutage = failure is { IsOutage: true } };
}

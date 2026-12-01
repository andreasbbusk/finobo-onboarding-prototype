using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.Modules.Address.Responses;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using CoreEnrichedProperty = FinoboPlatform.Core.Modules.Address.Enrichment.EnrichedProperty;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

// Not the enrich response itself: the validation generator skips every [JsonIgnore] member,
// and the response needs that attribute to omit absent keys.

/// <summary>The enriched property the caller confirmed, as <c>POST /address/enrich</c> returned it.</summary>
public sealed class EnrichedPropertyInput : EnrichedPropertyFields
{
    /// <summary>What the caller failed to send when the blob is too large.</summary>
    internal const string EnrichmentDataTooLarge = "enrichmentData is larger than the contract allows";

    /// <summary>
    /// Where the provider's <c>estimatedValue</c> came from, <c>avm</c>, <c>last_sale</c> or
    /// <c>public_valuation</c>, as the enrich response said. May be omitted.
    /// </summary>
    [JsonPropertyName("estimatedValueSignal")]
    [JsonPropertyOrder(1)]
    [OptionalAllowedValues(PropertyValueSignals.Avm, PropertyValueSignals.LastSale, PropertyValueSignals.PublicValuation)]
    public string EstimatedValueSignal { get; set; } = null!;

    /// <summary>
    /// Where <c>estimatedValue</c> came from: <c>raadtilbolig</c> for the server's own
    /// enrichment, <c>user_input</c> where the customer corrected it. May be omitted.
    /// </summary>
    [JsonPropertyName("estimatedValueSource")]
    [JsonPropertyOrder(1)]
    [OptionalAllowedValues(PropertyValueSources.Raadtilbolig, PropertyValueSources.UserInput)]
    public string EstimatedValueSource { get; set; } = null!;

    /// <summary>
    /// Opaque provenance produced by this API and echoed back unchanged into registration.
    /// Nothing in it is a contract; capped at 32 768 serialized characters.
    /// </summary>
    [JsonPropertyName("enrichmentData")]
    [JsonPropertyOrder(1)]
    public IReadOnlyDictionary<string, JsonElement> EnrichmentData { get; set; } = null!;

    // Not IValidatableObject: a failure on a nested type skips the request's own Validate and drops its other errors.
    /// <summary>The size rule the published schema cannot carry, reported under the request's <paramref name="member"/>.</summary>
    internal IEnumerable<ValidationResult> ValidateEnrichmentData(string member)
    {
        if (EnrichmentData is { } enrichmentData
            && EnrichedPropertyRules.SerializedLengthOf(enrichmentData) > EnrichedPropertyRules.EnrichmentDataMaxJsonLength)
        {
            yield return new ValidationResult(EnrichmentDataTooLarge, [$"{member}.{nameof(EnrichmentData)}"]);
        }
    }

    /// <summary>The provider's slug the caller echoed in <see cref="EnrichmentData"/>, if it is text.</summary>
    internal string? EnrichmentSlug() =>
        EnrichmentData?.GetValueOrDefault(CoreEnrichedProperty.EnrichmentDataSlugKey) is { ValueKind: JsonValueKind.String } slug
            ? slug.GetString()
            : null;

    // Into the address module's Core record rather than a second domain shape: its
    // Address and City trim on assignment, which is where the contract's trim lives.
    /// <summary>The property as the domain takes it.</summary>
    internal CoreEnrichedProperty ToProperty() =>
        new()
        {
            Address = Address,
            ZipCode = ZipCode,
            City = City,
            PropertyType = PropertyType,
            SquareMeters = SquareMeters,
            EstimatedValue = EstimatedValue,
            EstimatedValueSignal = EstimatedValueSignal,
            EstimatedValueSource = EstimatedValueSource,
            BbrNumber = BbrNumber,
            EnrichmentData = EnrichmentData,
            RegisteredLoans = [],
        };
}

using System.Text.Json.Serialization;
using FinoboPlatform.Api.Modules.Onboarding.Responses;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using CoreEnrichment = FinoboPlatform.Core.Modules.Address.Enrichment;

namespace FinoboPlatform.Api.Modules.Address.Responses;

/// <summary>The answer to <c>POST /address/enrich</c>.</summary>
public sealed record EnrichAddressResponse
{
    /// <summary>Everything known about the address that was asked for.</summary>
    [JsonPropertyName("property")]
    public required EnrichedProperty Property { get; init; }

    // Beside the property rather than in it: the client echoes the property into registration.
    /// <summary>
    /// The mortgages and bank loans registered against the property that carry a balance. Empty means none
    /// Råd til Bolig knows of, or that it did not answer, not that the property has no debt.
    /// </summary>
    [JsonPropertyName("registeredLoans")]
    public required IReadOnlyList<RegisteredLoan> RegisteredLoans { get; init; }

    /// <summary>The listed bank the registered loans point to, to preselect as the customer's. Null where none does.</summary>
    [JsonPropertyName("suggestedBank")]
    public required BankResponse? SuggestedBank { get; init; }

    /// <summary>The published shape of a core enriched property and the bank its loans suggest.</summary>
    internal static EnrichAddressResponse From(CoreEnrichment.EnrichedProperty property, BankOption? suggestedBank) =>
        new()
        {
            Property = EnrichedProperty.From(property),
            RegisteredLoans = [.. property.RegisteredLoans.Select(RegisteredLoan.From)],
            SuggestedBank = suggestedBank is null ? null : new BankResponse(suggestedBank.Name),
        };
}

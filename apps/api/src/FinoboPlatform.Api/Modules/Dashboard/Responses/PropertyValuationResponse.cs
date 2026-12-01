using System.Text.Json.Serialization;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Dashboard;

namespace FinoboPlatform.Api.Modules.Dashboard.Responses;

// Read and write share one precision: a value carries the limit of the propertyValue it is written from.

/// <summary>One entry in the caller's append-only property valuation log.</summary>
/// <param name="CreatedAt">When the valuation was written, UTC, ISO 8601.</param>
/// <param name="Value">The valuation in kroner.</param>
/// <param name="Source">
/// Where the value came from: <c>avm</c>, <c>last_sale</c>, <c>public_valuation</c> or <c>user_input</c>.
/// </param>
public sealed record PropertyValuationResponse(
    [property: JsonPropertyName("created_at")] DateTime CreatedAt,
    [property: JsonPropertyName("value")]
    [property: MaxDecimals(DanishKroner.Decimals)]
    decimal Value,
    [property: JsonPropertyName("source")] string Source)
{
    /// <summary>The published shape of a core property valuation.</summary>
    internal static PropertyValuationResponse From(PropertyValuation valuation)
    {
        ArgumentNullException.ThrowIfNull(valuation);

        return new PropertyValuationResponse(
            valuation.RecordedAt,
            valuation.Value,
            valuation.Source);
    }
}

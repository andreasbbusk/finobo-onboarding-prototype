using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>A rate-quote answer: one quote per institute and loan variant.</summary>
internal sealed record RateQuoteResponse
{
    /// <summary>The quotes, available or not.</summary>
    [JsonPropertyName("quotes")]
    public required IReadOnlyList<RateQuote> Quotes { get; init; }
}

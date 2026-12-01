using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>The property a rate quote is priced against: its value only, as the endpoint takes no address.</summary>
internal sealed record RateQuoteProperty
{
    /// <summary>The market value in kroner.</summary>
    [JsonPropertyName("value")]
    public required decimal Value { get; init; }
}

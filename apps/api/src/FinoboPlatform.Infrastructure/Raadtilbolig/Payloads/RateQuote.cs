using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>One institute's quote for one loan variant.</summary>
internal sealed record RateQuote
{
    /// <summary>The mortgage institute: a name, or an object such as <c>{"Other": "…"}</c>.</summary>
    [JsonPropertyName("institute")]
    public required JsonElement Institute { get; init; }

    /// <summary>The loan variant: a name such as <c>FKort</c>, or an object for a reference rate.</summary>
    [JsonPropertyName("loan_variant")]
    public required JsonElement LoanVariant { get; init; }

    /// <summary>Whether the provider could price the variant at all.</summary>
    [JsonPropertyName("available")]
    public required bool Available { get; init; }

    /// <summary>The yearly interest rate in percent.</summary>
    [JsonPropertyName("interest_rate")]
    public decimal? InterestRatePercent { get; init; }

    /// <summary>The yearly contribution the institute charges on the debt, in percent.</summary>
    [JsonPropertyName("contribution_rate")]
    public decimal? ContributionRatePercent { get; init; }
}

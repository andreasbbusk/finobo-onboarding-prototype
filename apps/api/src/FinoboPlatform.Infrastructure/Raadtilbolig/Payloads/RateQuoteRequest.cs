using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>A rate-quote request: the loan variants to price, on what principal, against which property.</summary>
internal sealed record RateQuoteRequest
{
    /// <summary>The principal to price, in kroner.</summary>
    [JsonPropertyName("principal")]
    public required decimal Principal { get; init; }

    /// <summary>The property the loan is secured on.</summary>
    [JsonPropertyName("property")]
    public required RateQuoteProperty Property { get; init; }

    /// <summary>The loan variants to quote, such as <c>FKort</c>.</summary>
    [JsonPropertyName("loan_variants")]
    public required IReadOnlyList<string> LoanVariants { get; init; }

    /// <summary>The years at the start of the loan that repay nothing.</summary>
    [JsonPropertyName("interest_only_terms")]
    public required int InterestOnlyYears { get; init; }
}

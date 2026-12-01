using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>The provider's note that part of a property answer is missing. Its message is provider text, so it is never bound.</summary>
internal sealed record HousingDataError
{
    /// <summary>Why the data is missing, such as <c>tinglysning_unavailable</c>.</summary>
    [JsonPropertyName("code")]
    public string? Code { get; init; }
}

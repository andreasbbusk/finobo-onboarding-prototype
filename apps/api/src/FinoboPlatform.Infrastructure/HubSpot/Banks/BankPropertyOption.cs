using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.HubSpot.Banks;

/// <summary>One option of the bank property.</summary>
internal sealed record BankPropertyOption
{
    /// <summary>What the customer sees.</summary>
    [JsonPropertyName("label")]
    public required string Label { get; init; }

    /// <summary>What a write sends.</summary>
    [JsonPropertyName("value")]
    public required string Value { get; init; }

    /// <summary>Whether HubSpot no longer offers it.</summary>
    [JsonPropertyName("hidden")]
    public required bool Hidden { get; init; }
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.HubSpot.Banks;

/// <summary>The bank property, modelled only for its options.</summary>
internal sealed record BankProperty : IJsonOnDeserialized
{
    /// <summary>Every option, the hidden ones included.</summary>
    [JsonPropertyName("options")]
    public required IReadOnlyList<BankPropertyOption> Options { get; init; }

    /// <summary>Refuses a null list, an option without a label or a value, or no visible option, which the transport reports as InvalidBody.</summary>
    /// <exception cref="JsonException">The options cannot replace the stored list.</exception>
    void IJsonOnDeserialized.OnDeserialized()
    {
        var readable = Options is not null
            && Options.All(option =>
                option is not null && !string.IsNullOrWhiteSpace(option.Label) && !string.IsNullOrWhiteSpace(option.Value))
            && Options.Any(option => !option.Hidden);

        if (!readable)
        {
            throw new JsonException("The bank property holds a null list, an option without a label or a value, or no visible option.");
        }
    }
}

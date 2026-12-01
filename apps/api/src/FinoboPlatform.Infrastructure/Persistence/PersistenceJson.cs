using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Persistence;

/// <summary>The JSON settings stored values and calculator audits are written with.</summary>
internal static class PersistenceJson
{
    // Non-ASCII runes unescaped, matching EnrichedPropertyRules.SerializedLengthOf, so a blob cannot pass its cap
    // and grow on write.
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // Enums by name, so a stored audit still reads right after an enum's members are reordered; snake case,
    // so a value source reads as property_value.source spells it.
    private static readonly JsonSerializerOptions AuditOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    /// <summary>Serializes a value for a JSON or JSONB column or argument.</summary>
    internal static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>Serializes a calculator audit's input or output, its enums spelled by snake-case name.</summary>
    internal static string SerializeAudit<T>(T value) => JsonSerializer.Serialize(value, AuditOptions);

    /// <summary>Deserializes a value read from a JSON or JSONB column.</summary>
    internal static T? Deserialize<T>(string value) => JsonSerializer.Deserialize<T>(value, Options);
}

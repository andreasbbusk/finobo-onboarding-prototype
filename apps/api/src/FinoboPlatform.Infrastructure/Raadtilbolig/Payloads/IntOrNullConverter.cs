using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>Binds a JSON integer that fits an <see cref="int"/>, and any other value as null, so one odd field never fails the whole answer.</summary>
internal sealed class IntOrNullConverter : JsonConverter<int?>
{
    public override int? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var value))
        {
            return value;
        }

        // Leaves the reader on an object's or array's last token, as the serializer requires.
        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, int? value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value, options);
}

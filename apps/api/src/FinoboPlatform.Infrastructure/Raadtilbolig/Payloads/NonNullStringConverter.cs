using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>Binds a string the provider must not send as null, so a null fails the bind like any drifted field.</summary>
internal sealed class NonNullStringConverter : JsonConverter<string>
{
    /// <summary>Hands a null token to <see cref="Read"/>, which the serializer would otherwise bind unseen.</summary>
    public override bool HandleNull => true;

    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetString() ?? throw new JsonException();

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}

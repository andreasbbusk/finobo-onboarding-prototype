using System.Text.Json.Nodes;

namespace FinoboPlatform.Api.OpenApi.ResponseValidation;

/// <summary>Reads an absent JSON object as an empty sequence, so no call site needs a null test.</summary>
// Not nested inside its caller and not file-scoped: C# forbids extension methods in a
// nested class, and a file-scoped type is invisible to the sibling that calls this.
internal static class JsonObjectExtensions
{
    /// <summary>The object's members.</summary>
    /// <returns>Its key/value pairs, or an empty sequence where the object is absent.</returns>
    internal static IEnumerable<KeyValuePair<string, JsonNode?>> OrEmpty(this JsonObject? value) =>
        value ?? Enumerable.Empty<KeyValuePair<string, JsonNode?>>();
}

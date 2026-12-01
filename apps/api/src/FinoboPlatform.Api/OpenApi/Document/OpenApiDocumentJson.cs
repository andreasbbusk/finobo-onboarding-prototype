using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.OpenApi;

namespace FinoboPlatform.Api.OpenApi.Document;

/// <summary>
/// Renders an <see cref="OpenApiDocument"/> as the JSON the build writes to <c>apps/api/openapi.json</c>.
/// </summary>
internal static class OpenApiDocumentJson
{
    /// <summary>The document serialized to a JSON object.</summary>
    /// <exception cref="InvalidOperationException">The document did not serialize to an object.</exception>
    internal static JsonObject Serialize(OpenApiDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var text = new StringWriter(CultureInfo.InvariantCulture);
        document.SerializeAsV31(new OpenApiJsonWriter(text));

        return JsonNode.Parse(text.ToString())?.AsObject()
            ?? throw new InvalidOperationException("The OpenAPI document did not serialize to a JSON object.");
    }
}

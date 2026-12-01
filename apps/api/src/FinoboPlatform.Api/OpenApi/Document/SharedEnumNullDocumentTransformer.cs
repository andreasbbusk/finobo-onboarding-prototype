using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace FinoboPlatform.Api.OpenApi.Document;

/// <summary>
/// Removes the <c>null</c> the emitter injects into a shared enum component; a schema transformer
/// runs too early to see it. See <c>docs/api/reference/schema-emission.md</c>.
/// </summary>
internal sealed class SharedEnumNullDocumentTransformer : IOpenApiDocumentTransformer
{
    /// <summary>Strips the injected <c>null</c> from every enum in the document's components.</summary>
    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);

        foreach (var schema in document.Components?.Schemas?.Values ?? [])
        {
            StripNullFromEnums(schema);
        }

        return Task.CompletedTask;
    }

    /// <summary>Walks a component and its sub-schemas.</summary>
    // The caller's loop already reaches every component, so skipping a reference here still ends a
    // self-referencing shape.
    private static void StripNullFromEnums(IOpenApiSchema? schema)
    {
        if (schema is not OpenApiSchema concrete)
        {
            return;
        }

        RemoveNullMembers(concrete.Enum);

        StripNullFromEnums(concrete.Items);
        StripNullFromEnums(concrete.AdditionalProperties);
        StripNullFromEnums(concrete.Not);

        foreach (var child in Children(concrete))
        {
            StripNullFromEnums(child);
        }
    }

    private static IEnumerable<IOpenApiSchema> Children(OpenApiSchema schema) =>
        (schema.Properties?.Values ?? [])
            .Concat(schema.OneOf ?? [])
            .Concat(schema.AnyOf ?? [])
            .Concat(schema.AllOf ?? []);

    private static void RemoveNullMembers(IList<JsonNode>? values)
    {
        if (values is null)
        {
            return;
        }

        for (var index = values.Count - 1; index >= 0; index--)
        {
            if (values[index] is null)
            {
                values.RemoveAt(index);
            }
        }
    }
}

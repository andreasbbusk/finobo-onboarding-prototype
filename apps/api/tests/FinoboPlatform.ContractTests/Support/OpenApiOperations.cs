using System.Text.Json.Nodes;

namespace FinoboPlatform.ContractTests.Support;

/// <summary>Reads the operations out of an OpenAPI document as JSON, the shape everything downstream consumes.</summary>
internal static class OpenApiOperations
{
    // Its own method list and traversal rather than ResponseContract's, so a bug there cannot hide here.
    private static readonly string[] HttpMethods =
        ["get", "put", "post", "delete", "options", "head", "patch", "trace"];

    /// <summary>Every operation the document declares, one per method and path.</summary>
    internal static IReadOnlyList<DocumentedOperation> Of(JsonObject document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return
        [
            .. from path in document["paths"]?.AsObject() ?? []
               from method in HttpMethods
               let operation = path.Value?[method]
               where operation is not null
               select new DocumentedOperation(
                   $"{method.ToUpperInvariant()} {path.Key}",
                   operation["operationId"]?.GetValue<string>(),
                   operation["summary"]?.GetValue<string>(),
                   [.. (operation["tags"]?.AsArray() ?? []).Select(tag => tag!.GetValue<string>())])
        ];
    }

    /// <summary>One operation, as the document publishes it.</summary>
    /// <param name="Location">The method and path, for a failure message.</param>
    /// <param name="Summary">The summary, which marks a stub (see the <c>stub-endpoint</c> skill).</param>
    internal sealed record DocumentedOperation(string Location, string? OperationId, string? Summary, IReadOnlyList<string> Tags);
}

using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;

namespace FinoboPlatform.Api.OpenApi.ResponseValidation;

/// <summary>
/// The published response schemas by operation id and status code, compiled: rule 6's response
/// half. See <c>docs/api/reference/contract-enforcement.md</c>.
/// </summary>
internal sealed class ResponseContract
{
    private const string JsonContentType = "application/json";

    private static readonly string[] HttpMethods =
        ["get", "put", "post", "delete", "options", "head", "patch", "trace"];

    // In JSON Schema 2020-12 `format` is only an annotation, so without this the restored
    // format: email would be published and never enforced.
    private static readonly EvaluationOptions Options = new()
    {
        OutputFormat = OutputFormat.List,
        RequireFormatValidation = true,
    };

    private readonly IReadOnlyDictionary<ResponseKey, JsonSchema> _schemas;

    private ResponseContract(IReadOnlyDictionary<ResponseKey, JsonSchema> schemas) => _schemas = schemas;

    /// <summary>The compiled response schemas of every operation the document names.</summary>
    internal static ResponseContract FromDocument(JsonObject document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var components = document["components"];
        var schemas = new Dictionary<ResponseKey, JsonSchema>();

        foreach (var (operationId, operation) in Operations(document))
        {
            foreach (var (statusCode, schema) in JsonResponseSchemas(operation))
            {
                schemas[new ResponseKey(operationId, statusCode)] = Compile(components, schema);
            }
        }

        return new ResponseContract(schemas);
    }

    /// <summary>The compiled schema for one operation and status code.</summary>
    /// <returns>True where the document publishes a JSON response for that pair.</returns>
    internal bool TryGetSchema(string operationId, int statusCode, out JsonSchema schema) =>
        _schemas.TryGetValue(new ResponseKey(operationId, statusCode), out schema!);

    /// <summary>Where a body disagrees with its schema.</summary>
    /// <returns>One line per violation, empty where the body is valid.</returns>
    internal static IReadOnlyList<string> Violations(JsonSchema schema, JsonElement body)
    {
        ArgumentNullException.ThrowIfNull(schema);

        var result = schema.Evaluate(body, Options);
        if (result.IsValid)
        {
            return [];
        }

        return [.. (result.Details ?? []).SelectMany(Describe)];
    }

    private static IEnumerable<string> Describe(EvaluationResults detail)
    {
        if (detail.IsValid || detail.Errors is not { Count: > 0 } errors)
        {
            return [];
        }

        var location = detail.InstanceLocation.ToString();
        var instance = string.IsNullOrEmpty(location) ? "/" : location;

        return errors.Select(error => $"{instance}: {error.Value}");
    }

    /// <summary>Every operation in the document that carries an explicit id.</summary>
    private static IEnumerable<(string OperationId, JsonObject Operation)> Operations(JsonObject document)
    {
        foreach (var pathItem in (document["paths"]?.AsObject()).OrEmpty())
        {
            foreach (var method in HttpMethods)
            {
                if (pathItem.Value?[method] is not JsonObject operation ||
                    operation["operationId"]?.GetValue<string>() is not { } operationId)
                {
                    continue;
                }

                yield return (operationId, operation);
            }
        }
    }

    private static IEnumerable<(int StatusCode, JsonNode Schema)> JsonResponseSchemas(JsonObject operation)
    {
        foreach (var response in (operation["responses"]?.AsObject()).OrEmpty())
        {
            if (int.TryParse(response.Key, out var statusCode) &&
                response.Value?["content"]?[JsonContentType]?["schema"] is { } schema)
            {
                yield return (statusCode, schema);
            }
        }
    }

    /// <summary>
    /// Wraps one response schema in a self-contained 2020-12 document. The components go in
    /// unchanged so the schema's own <c>$ref</c>s, written against the OpenAPI root, resolve.
    /// </summary>
    // unevaluatedProperties: false catches an unpublished extra field, which the generated
    // strictObject client would fail to parse. Top level only.
    private static JsonSchema Compile(JsonNode? components, JsonNode schema)
    {
        var wrapper = new JsonObject
        {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["$defs"] = new JsonObject { ["response"] = schema.DeepClone() },
            ["$ref"] = "#/$defs/response",
            ["unevaluatedProperties"] = false,
        };

        if (components is not null)
        {
            wrapper["components"] = components.DeepClone();
        }

        return JsonSchema.FromText(wrapper.ToJsonString());
    }

    private readonly record struct ResponseKey(string OperationId, int StatusCode);
}

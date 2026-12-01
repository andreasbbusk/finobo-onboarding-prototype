using System.Text.Json.Nodes;
using FinoboPlatform.Api.Modules.Onboarding.Requests;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace FinoboPlatform.Api.Modules.Onboarding;

/// <summary>
/// Publishes <see cref="LoanFieldRules.MaxLoansByCategory"/> on every request's loans, as data a client can
/// generate from, since JSON Schema has no keyword for a per-category count.
/// </summary>
internal sealed class LoanLimitsSchemaTransformer : IOpenApiSchemaTransformer
{
    private const string Extension = "x-max-loans-per-category";

    /// <summary>Adds the limits to a property holding request loans.</summary>
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        if (context.JsonPropertyInfo?.PropertyType == typeof(IReadOnlyList<LoanInput>))
        {
            // Sorted, so the committed document does not depend on the frozen dictionary's order.
            var limits = LoanFieldRules.MaxLoansByCategory
                .OrderBy(limit => limit.Key, StringComparer.Ordinal)
                .Select(limit => KeyValuePair.Create(limit.Key, (JsonNode?)limit.Value));

            schema.Extensions ??= new Dictionary<string, IOpenApiExtension>(StringComparer.Ordinal);
            schema.Extensions[Extension] = new JsonNodeExtension(new JsonObject(limits));
        }

        return Task.CompletedTask;
    }
}

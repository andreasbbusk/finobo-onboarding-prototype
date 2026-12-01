using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace FinoboPlatform.Api.OpenApi.Document;

/// <summary>
/// Restores the annotations the emitter drops, <see cref="EmailAddressAttribute"/>,
/// <see cref="AllowedValuesAttribute"/> and <see cref="OptionalAllowedValuesAttribute"/>, and publishes
/// <see cref="MaxDecimalsAttribute"/> as <c>multipleOf</c>, on body properties and parameters alike. See
/// <c>docs/api/reference/schema-emission.md</c>.
/// </summary>
internal sealed class DataAnnotationsSchemaTransformer : IOpenApiSchemaTransformer
{
    /// <summary>Applies the declaration's validation annotations to the emitted schema.</summary>
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        foreach (var annotation in AnnotationsOn(context))
        {
            Apply(schema, annotation);
        }

        return Task.CompletedTask;
    }

    /// <summary>The validation attributes that decide this schema: a body property's, or a parameter's.</summary>
    // A property wins outright: both are populated for a body's nested schemas, so a fallback would
    // copy the body parameter's attributes onto every property that has none.
    private static object[] AnnotationsOn(OpenApiSchemaTransformerContext context)
    {
        if (context.JsonPropertyInfo is { } property)
        {
            return property.AttributeProvider?.GetCustomAttributes(typeof(ValidationAttribute), inherit: true)
                ?? [];
        }

        var parameter = context.ParameterDescription?.ParameterDescriptor as IParameterInfoParameterDescriptor;

        return parameter?.ParameterInfo.GetCustomAttributes(typeof(ValidationAttribute), inherit: true) ?? [];
    }

    private static void Apply(OpenApiSchema schema, object annotation)
    {
        switch (annotation)
        {
            case EmailAddressAttribute:
                schema.Format = "email";
                break;

            // Every member, whatever the arity: skipping a multi-valued [AllowedValues] would drop the
            // constraint silently.
            case AllowedValuesAttribute allowed:
                schema.Enum = [.. allowed.Values.Select(Literal)];
                break;

            // Published like [AllowedValues]; the two differ only in accepting an absent value.
            case OptionalAllowedValuesAttribute optional:
                schema.Enum = [.. optional.Values.Select(Literal)];
                break;

            // One unit in the last place allowed: 0.01 for two.
            case MaxDecimalsAttribute places:
                schema.MultipleOf = new decimal(1, 0, 0, isNegative: false, scale: (byte)places.Decimals);
                break;

            default:
                break;
        }
    }

    /// <summary>
    /// A literal of the kinds the contracts use. An unsupported kind throws rather than
    /// being skipped: generation runs during the build, so a lost constraint would ship.
    /// </summary>
    private static JsonValue Literal(object? value) => value switch
    {
        bool flag => JsonValue.Create(flag),
        string text => JsonValue.Create(text),
        int number => JsonValue.Create(number),
        _ => throw new NotSupportedException(
            $"[AllowedValues] literal of type '{value?.GetType().Name ?? "null"}' has no OpenAPI mapping. " +
            "Add it to DataAnnotationsSchemaTransformer.Literal."),
    };
}

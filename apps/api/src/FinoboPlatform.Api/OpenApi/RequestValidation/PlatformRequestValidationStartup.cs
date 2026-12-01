using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace FinoboPlatform.Api.OpenApi.RequestValidation;

/// <summary>
/// Architecture rule 6's request half: applies the published DataAnnotations to the incoming body,
/// which minimal-API binding does not. See <c>docs/api/reference/contract-enforcement.md</c>.
/// </summary>
public static class PlatformRequestValidationStartup
{
    /// <summary>
    /// Registers model validation, the translator that routes a failure into the error path, and the
    /// binding rules for a null list item and a polymorphic body.
    /// </summary>
    // Stays in the project that maps the endpoints: the source generator behind AddValidation sees
    // only the types bound in its own compilation.
    public static void AddPlatformRequestValidation(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddValidation();
        builder.Services.AddSingleton<IProblemDetailsService, RequestValidationProblemTranslator>();
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            // JSON gives an object's keys no order, so the discriminator need not come first.
            options.SerializerOptions.AllowOutOfOrderMetadataProperties = true;
            options.SerializerOptions.TypeInfoResolver = options.SerializerOptions.TypeInfoResolver!
                .WithAddedModifier(RefuseNullItems)
                .WithAddedModifier(RefuseMissingDiscriminator);
        });
    }

    // Without its discriminator an abstract type cannot be created, which is a NotSupportedException and so a 500.
    private static void RefuseMissingDiscriminator(JsonTypeInfo typeInfo)
    {
        if (typeInfo.PolymorphismOptions is { } polymorphism && typeInfo.Type.IsAbstract)
        {
            typeInfo.CreateObject = () =>
                throw new JsonException($"The {polymorphism.TypeDiscriminatorPropertyName} discriminator is missing.");
        }
    }

    // Validation skips a null list item, so without this it reaches the handler and fails there as a 500.
    // shortcut: refuses null in a list of T? too, and no request has one; read element nullability when one does.
    private static void RefuseNullItems(JsonTypeInfo typeInfo)
    {
        foreach (var property in typeInfo.Properties)
        {
            if (property.Set is not { } set
                || property.PropertyType == typeof(string)
                || !property.PropertyType.IsAssignableTo(typeof(IEnumerable)))
            {
                continue;
            }

            property.Set = (target, value) =>
            {
                if (value is IEnumerable items && items.Cast<object?>().Contains(null))
                {
                    throw new JsonException("A list item is null.");
                }

                set(target, value);
            };
        }
    }
}

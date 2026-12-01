using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.AspNetCore.Http.Metadata;
using Xunit;

namespace FinoboPlatform.ContractTests.OpenApi;

/// <summary>
/// The two ways the request half of rule 6 fails silently: a published constraint nothing enforces.
/// The types come off the endpoint graph rather than a list, so a new DTO cannot escape them.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class RequestDtoContractTests
{
    [Fact]
    public async Task Every_type_bound_as_a_request_body_is_public()
    {
        var bound = await BoundRequestTypesAsync();

        // Assert.All passes over an empty sequence.
        Assert.NotEmpty(bound);

        Assert.All(bound, type => Assert.True(
            type.IsVisible,
            $"{type.FullName} is bound as a request body but is not public, so the validation source " +
            "generator skips it and its published constraints are enforced by nothing."));
    }

    [Fact]
    public async Task Every_request_field_the_document_publishes_as_required_is_enforced()
    {
        var required = await RequiredRequestFieldsAsync();

        Assert.NotEmpty(required);

        Assert.All(required, field => Assert.True(
            Enforces(field.Property),
            $"{field.Owner.Name}.{field.Property.Name} is published as required by openapi.json, but " +
            "neither the C# `required` modifier, [JsonRequired] nor a [Required] on a nullable member " +
            "makes an absent one a 400."));
    }

    /// <summary>Every type the application's endpoints bind a JSON body to.</summary>
    private static async Task<IReadOnlyList<Type>> BoundRequestTypesAsync()
    {
        await using var host = PlatformApiHost.Start();

        return
        [
            .. host.Endpoints
                .SelectMany(endpoint => endpoint.Metadata.OfType<IAcceptsMetadata>())
                .Select(accepts => accepts.RequestType)
                .OfType<Type>()
                .Distinct()
        ];
    }

    /// <summary>
    /// Each bound type with the properties the committed document requires, read from the document
    /// rather than from the reflection the assertion uses, since the document is the subject.
    /// </summary>
    private static async Task<IReadOnlyList<RequiredField>> RequiredRequestFieldsAsync()
    {
        var document = JsonNode.Parse(RepositorySources.Read(RepositorySources.OpenApiDocument))!.AsObject();
        var schemas = document["components"]?["schemas"]?.AsObject();

        return
        [
            .. from type in await BoundRequestTypesAsync()
               let schema = schemas?[type.Name]
               from name in schema?["required"]?.AsArray() ?? []
               select new RequiredField(type, PropertyNamed(type, name!.GetValue<string>()))
        ];
    }

    private static PropertyInfo PropertyNamed(Type type, string wireName) =>
        type.GetProperties().Single(property => WireNames.Of(property) == wireName);

    /// <summary>Whether an absent value for this property is a 400 rather than a default.</summary>
    private static bool Enforces(PropertyInfo property) =>
        property.GetCustomAttribute<RequiredMemberAttribute>() is not null
        || property.GetCustomAttribute<JsonRequiredAttribute>() is not null
        || (property.GetCustomAttribute<RequiredAttribute>() is not null && IsNullable(property));

    private static bool IsNullable(PropertyInfo property) =>
        !property.PropertyType.IsValueType || Nullable.GetUnderlyingType(property.PropertyType) is not null;

    private sealed record RequiredField(Type Owner, PropertyInfo Property);
}

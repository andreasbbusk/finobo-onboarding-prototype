using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.AspNetCore.Http.Metadata;
using Xunit;

namespace FinoboPlatform.ContractTests.OpenApi;

/// <summary>
/// The response half of the shape convention, as an equality: every key is <c>required</c> except
/// those the DTO may omit. A class with <c>init</c> properties drops the whole array at 0 warnings,
/// and for a new module the drift gate cannot see it.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class ResponseDtoContractTests
{
    /// <summary>The assembly whose types the emitter hoists into components.</summary>
    private static readonly Assembly ApiAssembly = typeof(Program).Assembly;

    [Fact]
    public async Task Every_response_key_is_published_as_required_unless_the_dto_may_omit_it()
    {
        var schemas = await ResponseSchemasAsync();

        // Assert.All passes over an empty sequence, and a discovery walk that found
        // nothing would make the whole guard vacuous.
        Assert.NotEmpty(schemas);

        Assert.All(schemas, schema =>
        {
            // No required key at all is the defect itself, so it cannot satisfy the equality below; a
            // contract that wants every key optional has to change this line.
            Assert.NotEmpty(schema.Required);

            Assert.Equal(schema.AlwaysWritten, schema.Required);
        });
    }

    [Fact]
    public async Task Every_response_the_document_publishes_is_reached_by_the_walk()
    {
        var walked = (await ResponseTypesAsync()).Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
        var published = PublishedResponseComponents();

        Assert.NotEmpty(published);
        Assert.Empty(published.Except(walked, StringComparer.Ordinal));
    }

    /// <summary>
    /// The component each operation's JSON response refers to, by its own walk of the committed
    /// document: walking it through the code under guard would hide the same bug twice.
    /// </summary>
    private static IReadOnlyCollection<string> PublishedResponseComponents()
    {
        var document = JsonNode.Parse(RepositorySources.Read(RepositorySources.OpenApiDocument))!.AsObject();

        return
        [
            .. from path in document["paths"]?.AsObject() ?? []
               from method in path.Value?.AsObject() ?? []
               from response in method.Value?["responses"]?.AsObject() ?? []
               let reference = response.Value?["content"]?["application/json"]?["schema"]?["$ref"]
               where reference is not null
               select reference.GetValue<string>().Split('/')[^1]
        ];
    }

    /// <summary>
    /// Every component schema the application answers with, paired with what its DTO always writes; a
    /// response type with no component fails rather than being skipped.
    /// </summary>
    private static async Task<IReadOnlyList<ResponseSchema>> ResponseSchemasAsync()
    {
        var document = JsonNode.Parse(RepositorySources.Read(RepositorySources.OpenApiDocument))!.AsObject();
        var components = document["components"]?["schemas"]?.AsObject();
        var schemas = new List<ResponseSchema>();

        foreach (var type in await ResponseTypesAsync())
        {
            var schema = components?[type.Name]?.AsObject();
            Assert.True(schema is not null, $"openapi.json publishes no component for {type.FullName}.");

            schemas.Add(ResponseSchema.Of(type, schema));
        }

        return schemas;
    }

    /// <summary>
    /// Every type reachable from a declared response body, read off the endpoint graph and transitive,
    /// because a nested object such as <c>Consent</c> is a component of its own.
    /// </summary>
    private static async Task<IReadOnlyList<Type>> ResponseTypesAsync()
    {
        await using var host = PlatformApiHost.Start();

        var declared = host.Endpoints
            .SelectMany(endpoint => endpoint.Metadata.OfType<IProducesResponseTypeMetadata>())
            .Select(metadata => metadata.Type)
            .OfType<Type>();

        var found = new HashSet<Type>();
        var pending = new Queue<Type>(declared.Where(IsComponent));

        while (pending.TryDequeue(out var type))
        {
            if (!found.Add(type))
            {
                continue;
            }

            foreach (var nested in ComponentsInside(type))
            {
                pending.Enqueue(nested);
            }
        }

        return [.. found];
    }

    private static IEnumerable<Type> ComponentsInside(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => Unwrapped(property.PropertyType))
            .Where(IsComponent);

    /// <summary>
    /// The type a schema is actually written for: past <c>Nullable&lt;T&gt;</c>, and
    /// past the collection an array-typed property publishes as <c>items</c>.
    /// </summary>
    private static Type Unwrapped(Type type)
    {
        var value = Nullable.GetUnderlyingType(type) ?? type;
        if (value == typeof(string))
        {
            return value;
        }

        var element = value.GetInterfaces()
            .FirstOrDefault(contract =>
                contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEnumerable<>));

        return element is null ? value : element.GetGenericArguments()[0];
    }

    private static bool IsComponent(Type type) =>
        type.Assembly == ApiAssembly && !type.IsEnum && type != typeof(string);

    /// <summary>One response component, from both sides.</summary>
    private sealed record ResponseSchema(
        Type Owner,
        IReadOnlyCollection<string> AlwaysWritten,
        IReadOnlyCollection<string> Required)
    {
        internal static ResponseSchema Of(Type type, JsonObject schema)
        {
            var published = (schema["properties"]?.AsObject() ?? []).Select(entry => entry.Key).ToHashSet(
                StringComparer.Ordinal);
            var omitted = OmittableKeysOf(type);

            return new ResponseSchema(
                type,
                [.. published.Except(omitted).Order(StringComparer.Ordinal)],
                [.. (schema["required"]?.AsArray() ?? [])
                    .Select(name => name!.GetValue<string>())
                    .Order(StringComparer.Ordinal)]);
        }

        /// <summary>
        /// The keys the DTO may leave off the wire, the contract's <c>.optional()</c> ones. Only a
        /// <see cref="JsonIgnoreAttribute"/> condition removes a key; a nullable member writes <c>null</c>.
        /// </summary>
        private static HashSet<string> OmittableKeysOf(Type type) =>
        [
            .. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition
                    is JsonIgnoreCondition.WhenWritingNull or JsonIgnoreCondition.WhenWritingDefault)
                .Select(WireNames.Of)
        ];
    }
}

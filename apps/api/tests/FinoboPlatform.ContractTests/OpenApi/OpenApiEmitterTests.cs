using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.ContractTests.Support.Probes;
using Json.Schema;
using Xunit;

namespace FinoboPlatform.ContractTests.OpenApi;

/// <summary>
/// The emitter behaviours the contract pipeline corrects, against <see cref="AnnotationProbe"/>
/// and <see cref="EnumOrderProbe"/>: constraints it drops silently, and decimals in the machine's culture.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OpenApiEmitterTests
{
    [Fact]
    public async Task Email_annotation_becomes_a_format()
    {
        var property = await AnnotationPropertyAsync("email");

        Assert.Equal("email", property["format"]?.GetValue<string>());
    }

    [Theory]
    [InlineData("accepted", true)]
    [InlineData("persisted", false)]
    public async Task Allowed_value_becomes_a_single_member_enum(string propertyName, bool expected)
    {
        var property = await AnnotationPropertyAsync(propertyName);
        var members = property["enum"]?.AsArray();

        Assert.NotNull(members);
        var literal = Assert.Single(members);

        // The JSON kind matters too: through the string-typed OpenApiSchema.Const the literal would be
        // "true", which no boolean satisfies.
        Assert.Equal(expected ? JsonValueKind.True : JsonValueKind.False, literal!.GetValueKind());
        Assert.Equal(expected, literal.GetValue<bool>());
    }

    [Fact]
    public async Task Allowed_values_become_every_member_of_the_enum()
    {
        var property = await AnnotationPropertyAsync("source");

        var members = property["enum"]?.AsArray();

        Assert.NotNull(members);
        Assert.Equal(["fast", "raadtilbolig"], members.Select(member => member!.GetValue<string>()));
    }

    [Fact]
    public async Task Max_decimals_become_a_multiple_of_one_unit_in_the_last_place()
    {
        var property = await AnnotationPropertyAsync("amount");

        Assert.Equal(0.01m, property["multipleOf"]?.GetValue<decimal>());
    }

    [Fact]
    public async Task Max_decimals_keep_a_decimal_point_under_a_comma_culture()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("da-DK");

        try
        {
            var property = await AnnotationPropertyAsync("amount");

            Assert.Equal(0.01m, property["multipleOf"]?.GetValue<decimal>());
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [InlineData("amount", "number")]
    [InlineData("term", "integer")]
    public async Task Numeric_properties_do_not_also_accept_a_string(string propertyName, string expectedType)
    {
        var property = await AnnotationPropertyAsync(propertyName);

        Assert.Equal(expectedType, property["type"]?.GetValue<string>());
        Assert.Null(property["pattern"]);
    }

    [Fact]
    public async Task Shared_enum_component_does_not_accept_null()
    {
        var document = await DocumentAsync();
        var component = document["components"]!["schemas"]!["ProbeRateType"]!;

        Assert.Equal(
            ["Fixed", "Variable"],
            component["enum"]!.AsArray().Select(member => member!.GetValue<string>()));

        // The members alone are half the claim: a `type` widened to ["null","string"] would still
        // accept null, and the transformer strips only `Enum`. The outcome holds either way.
        Assert.False(Accepts(component, "null"));
        Assert.True(Accepts(component, "\"Fixed\""));
    }

    /// <summary>Whether a component schema, on its own, admits an instance.</summary>
    private static bool Accepts(JsonNode component, string instance)
    {
        var schema = JsonSchema.FromText(component.ToJsonString());
        using var payload = JsonDocument.Parse(instance);

        return schema.Evaluate(payload.RootElement).IsValid;
    }

    [Fact]
    public async Task Nullability_stays_on_the_use_site()
    {
        var document = await DocumentAsync();
        var property = document["components"]!["schemas"]!["EnumOrderProbe"]!["properties"]!["maybeRate"]!;

        var alternatives = property["oneOf"]!.AsArray().Select(alternative => alternative!["type"]?.GetValue<string>());

        Assert.Contains("null", alternatives);
    }

    private static async Task<JsonNode> AnnotationPropertyAsync(string propertyName)
    {
        var document = await DocumentAsync();

        return document["components"]!["schemas"]!["AnnotationProbe"]!["properties"]![propertyName]!;
    }

    private static async Task<JsonObject> DocumentAsync()
    {
        await using var host = await OpenApiProbeHost.StartAsync();

        return await host.GetDocumentAsync();
    }
}

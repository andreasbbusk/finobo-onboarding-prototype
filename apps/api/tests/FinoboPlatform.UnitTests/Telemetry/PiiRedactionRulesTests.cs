using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Xunit;

namespace FinoboPlatform.UnitTests.Telemetry;

/// <summary>The rules file a host refuses to start with, each a one-edit break of a well-formed one.</summary>
public sealed class PiiRedactionRulesTests
{
    private const string WellFormed =
        """{"keys":{"exact":{"always":["code"],"personal":["email"]},"queries":["querystring"],"patterns":{"always":["token"],"personal":["phone"]}},"values":[{"tier":"always","pattern":"x","flags":"s","replacement":"y"}]}""";

    public static TheoryData<string, Type> Broken => new()
    {
        { WellFormed[..^1], typeof(JsonException) },
        { WellFormed.Replace("\"flags\"", "\"flag\"", StringComparison.Ordinal), typeof(JsonException) },
        { WellFormed.Replace("\"flags\":\"s\"", "\"flags\":\"g\"", StringComparison.Ordinal), typeof(InvalidOperationException) },
        { WellFormed.Replace("\"flags\":\"s\"", "\"flags\":\"i\"", StringComparison.Ordinal), typeof(InvalidOperationException) },
        { WellFormed.Replace("\"flags\":\"s\"", "\"flags\":\"ss\"", StringComparison.Ordinal), typeof(InvalidOperationException) },
        { WithTier("sometimes"), typeof(InvalidOperationException) },
        { WithTier("Always"), typeof(InvalidOperationException) },
        { WithTier("ALWAYS"), typeof(InvalidOperationException) },
        { WithTier("Personal"), typeof(InvalidOperationException) },
        { WithTier(" always"), typeof(InvalidOperationException) },
        { WithTier("always "), typeof(InvalidOperationException) },
        { WithTier("always, personal"), typeof(InvalidOperationException) },
        { WithTier("always,personal"), typeof(InvalidOperationException) },
        { WellFormed.Replace("\"tier\":\"always\",", "", StringComparison.Ordinal), typeof(JsonException) },
        { WellFormed.Replace("[\"email\"]", "[\"Email\"]", StringComparison.Ordinal), typeof(InvalidOperationException) },
        { WellFormed.Replace("[\"code\"]", "[]", StringComparison.Ordinal), typeof(InvalidOperationException) },
        { WellFormed.Replace("[\"code\"]", "[\"Code\"]", StringComparison.Ordinal), typeof(InvalidOperationException) },
        { WellFormed.Replace("[\"querystring\"]", "[\"query_string\"]", StringComparison.Ordinal), typeof(InvalidOperationException) },
        { WellFormed.Replace("\"pattern\":\"x\"", "\"pattern\":\"(\"", StringComparison.Ordinal), typeof(RegexParseException) },
        { WellFormed[..^1] + ",\"values\":[{\"pattern\":\"z\",\"flags\":\"\",\"replacement\":\"w\"}]}", typeof(JsonException) },
        { WellFormed.Replace("\"keys\"", "\"KEYS\"", StringComparison.Ordinal), typeof(JsonException) },
        { WithKeyPattern("apiKey$"), typeof(InvalidOperationException) },
        { WithKeyPattern("api_key"), typeof(InvalidOperationException) },
        { WithKeyPattern(@"[0-9]\x41Key"), typeof(InvalidOperationException) },
        { WithKeyPattern("a)|(?:b"), typeof(RegexParseException) },
    };

    [Fact]
    public void Loads_the_well_formed_file() => Assert.NotNull(Parse(WellFormed));

    [Theory]
    [InlineData("[0-9]")]
    [InlineData("[^A-Z]")]
    [InlineData(@"k")]
    public void Loads_a_key_pattern_whose_syntax_holds_an_upper_case_letter_or_a_dash(string pattern) =>
        Assert.NotNull(Parse(WithKeyPattern(pattern)));

    [Theory]
    [MemberData(nameof(Broken))]
    public void Refuses_a_broken_file(string json, Type expected) =>
        Assert.IsType(expected, Record.Exception(() => Parse(json)));

    private static string WithKeyPattern(string pattern) =>
        WellFormed.Replace("[\"token\"]", $"[{JsonSerializer.Serialize(pattern)}]", StringComparison.Ordinal);

    [Fact]
    public void Applies_the_always_tier_before_the_personal_tier()
    {
        var rules = Parse(WellFormed.Replace(
            """[{"tier":"always","pattern":"x","flags":"s","replacement":"y"}]""",
            """[{"tier":"personal","pattern":"x","flags":"","replacement":"P"},{"tier":"always","pattern":"x","flags":"","replacement":"A"}]""",
            StringComparison.Ordinal));

        Assert.Equal("A", rules.ScrubString("x", RedactionContext.OutsideErrorEvent));
    }

    [Fact]
    public void Gives_up_on_a_pattern_that_backtracks_past_the_timeout()
    {
        var rules = Parse(WithValuePattern("q(?:a|aa)*b"));

        Assert.Throws<RegexMatchTimeoutException>(() => rules.ScrubString($"q{new string('a', 40)}c", RedactionContext.OutsideErrorEvent));
    }

    private static string WithTier(string tier) =>
        WellFormed.Replace("\"tier\":\"always\"", $"\"tier\":{JsonSerializer.Serialize(tier)}", StringComparison.Ordinal);

    private static string WithValuePattern(string pattern) =>
        WellFormed.Replace("\"pattern\":\"x\"", $"\"pattern\":{JsonSerializer.Serialize(pattern)}", StringComparison.Ordinal);

    private static PiiRedactionRules Parse(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return PiiRedactionRules.Parse(stream);
    }
}

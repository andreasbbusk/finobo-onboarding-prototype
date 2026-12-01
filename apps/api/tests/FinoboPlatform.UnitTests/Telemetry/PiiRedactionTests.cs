using System.Diagnostics;
using System.Text.Json.Nodes;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Xunit;

namespace FinoboPlatform.UnitTests.Telemetry;

/// <summary>
/// Every case in <c>apps/api/pii-redaction.cases.json</c>, the specification for what is allowed to
/// leave the process in a Sentry payload: anything but an error event, and an error event.
/// </summary>
public sealed class PiiRedactionTests
{
    // Linear work on these inputs takes milliseconds; a rule that backtracks quadratically runs into minutes,
    // or into .NET's match timeout first.
    private static readonly TimeSpan LongInputBudget = TimeSpan.FromSeconds(2);

    private static readonly JsonObject Cases = ReadCases();

    public PiiRedactionTests() => PiiRedaction.EnsureRulesLoaded();

    public static TheoryData<string> AlwaysKeys => [.. Strings("alwaysKeys")];

    public static TheoryData<string> PersonalKeys => [.. Strings("personalKeys")];

    public static TheoryData<string> SafeKeys => [.. Strings("safeKeys")];

    public static TheoryData<string, string, string> Payloads =>
    [
        .. Cases["payloads"]!.AsArray().Select(pair => (
            pair!["input"]!.ToJsonString(),
            pair["expected"]!.ToJsonString(),
            pair["expectedOnErrorEvent"]!.ToJsonString())),
    ];

    public static TheoryData<int, string, int> LongInputs =>
    [
        .. Cases["longInputs"]!.AsArray().Select(entry => (
            entry!["rule"]!.GetValue<int>(),
            entry["text"]!.GetValue<string>(),
            entry["repeat"]!.GetValue<int>())),
    ];

    [Fact]
    public void Has_a_long_input_for_every_value_rule() =>
        Assert.Equal(
            Enumerable.Range(0, ShippedRules()["values"]!.AsArray().Count),
            Cases["longInputs"]!.AsArray().Select(entry => entry!["rule"]!.GetValue<int>()).Distinct().Order());

    [Theory]
    [MemberData(nameof(LongInputs))]
    public void Scrubs_a_long_adversarial_input_in_linear_time(int rule, string text, int repeat)
    {
        var input = JsonValue.Create(string.Concat(Enumerable.Repeat(text, repeat)));
        var watch = Stopwatch.StartNew();

        PiiRedaction.Scrub(input);
        PiiRedaction.ScrubErrorEvent(input);

        Assert.True(watch.Elapsed < LongInputBudget, $"Rule {rule}'s long input took {watch.Elapsed}.");
    }

    [Theory]
    [MemberData(nameof(AlwaysKeys))]
    public void Filters_the_value_under_an_always_key_everywhere(string key)
    {
        Assert.Equal(PiiRedaction.Filtered, ScrubbedValueUnder(key, PiiRedaction.Scrub));
        Assert.Equal(PiiRedaction.Filtered, ScrubbedValueUnder(key, PiiRedaction.ScrubErrorEvent));
    }

    [Theory]
    [MemberData(nameof(PersonalKeys))]
    public void Keeps_the_value_under_a_personal_key_only_on_an_error_event(string key)
    {
        Assert.Equal(PiiRedaction.Filtered, ScrubbedValueUnder(key, PiiRedaction.Scrub));
        Assert.Equal("value", ScrubbedValueUnder(key, PiiRedaction.ScrubErrorEvent));
    }

    [Theory]
    [MemberData(nameof(SafeKeys))]
    public void Keeps_the_value_under_a_safe_key(string key)
    {
        Assert.Equal("value", ScrubbedValueUnder(key, PiiRedaction.Scrub));
        Assert.Equal("value", ScrubbedValueUnder(key, PiiRedaction.ScrubErrorEvent));
    }

    [Theory]
    [MemberData(nameof(Payloads))]
    public void Scrubs_the_payload_to_the_expected_output(string input, string expected, string expectedOnErrorEvent)
    {
        Assert.Equal(expected, PiiRedaction.Scrub(JsonNode.Parse(input))?.ToJsonString());
        Assert.Equal(expectedOnErrorEvent, PiiRedaction.ScrubErrorEvent(JsonNode.Parse(input))?.ToJsonString());
    }

    private static string ScrubbedValueUnder(string key, Func<JsonNode?, JsonNode?> scrub) =>
        scrub(new JsonObject { [key] = "value" })![key]!.GetValue<string>();

    private static IEnumerable<string> Strings(string listName) =>
        Cases[listName]!.AsArray().Select(entry => entry!.GetValue<string>());

    private static JsonObject ShippedRules()
    {
        using var stream = typeof(PiiRedaction).Assembly.GetManifestResourceStream("pii-redaction.json")
            ?? throw new InvalidOperationException("FinoboPlatform.Infrastructure does not embed pii-redaction.json.");
        return JsonNode.Parse(stream)!.AsObject();
    }

    private static JsonObject ReadCases()
    {
        using var stream = typeof(PiiRedactionTests).Assembly.GetManifestResourceStream("pii-redaction.cases.json")
            ?? throw new InvalidOperationException("The test assembly does not embed pii-redaction.cases.json.");
        return JsonNode.Parse(stream)!.AsObject();
    }
}

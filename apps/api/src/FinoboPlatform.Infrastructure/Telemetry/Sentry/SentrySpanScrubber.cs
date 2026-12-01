using System.Diagnostics;
using System.Globalization;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>Applies the PII rules to a finished span. See <c>docs/api/shared/telemetry/sentry/traces.md</c>.</summary>
internal static class SentrySpanScrubber
{
    /// <summary>Redacts the span's name, attributes and status description in place, and clears its trace state.</summary>
    /// <exception cref="Exception">Any exception an attribute's value throws while it is read.</exception>
    /// <exception cref="InvalidOperationException">An attribute key repeats.</exception>
    internal static void Scrub(Activity span)
    {
        var rules = PiiRedaction.Rules;
        var tags = span.TagObjects.ToList();

        // SetTag rewrites only the first entry under a key, so a repeat would leave its raw value behind.
        if (tags.DistinctBy(tag => tag.Key).Count() != tags.Count)
        {
            throw new InvalidOperationException("A span attribute key repeats.");
        }

        span.DisplayName = rules.ScrubString(span.DisplayName, RedactionContext.OutsideErrorEvent);
        foreach (var (key, value) in tags)
        {
            span.SetTag(key, ScrubAttribute(rules, key, value));
        }

        if (span.StatusDescription is { } description)
        {
            span.SetStatus(span.Status, rules.ScrubString(description, RedactionContext.OutsideErrorEvent));
        }

        // A caller's tracestate is free text the rules cannot judge.
        span.TraceStateString = null;
    }

    /// <summary>The value an attribute ships with: the filter marker under a sensitive key, otherwise the value scrubbed.</summary>
    /// <exception cref="Exception">Any exception the value throws while it is read.</exception>
    internal static object? ScrubAttribute(PiiRedactionRules rules, string key, object? value) =>
        rules.IsSensitiveKey(key, RedactionContext.OutsideErrorEvent) ? PiiRedaction.Filtered : ScrubValue(rules, key, value);

    private static object? ScrubValue(PiiRedactionRules rules, string key, object? value) => value switch
    {
        null or bool or int or long or double or bool[] or int[] or long[] or double[] => value,
        // A query value can be anything a caller typed, an address among them, which no rule recognises.
        string query when rules.IsQueryKey(key) => rules.ScrubQuery(query, RedactionContext.OutsideErrorEvent),
        string text => rules.ScrubString(text, RedactionContext.OutsideErrorEvent),
        Array array => array.Cast<object?>().Select(element => ScrubText(rules, element)).ToArray(),
        _ => ScrubText(rules, value),
    };

    // Any other value leaves as its scrubbed text, so a collection leaves as its type name and none of its entries.
    private static string ScrubText(PiiRedactionRules rules, object? value) =>
        rules.ScrubString(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty, RedactionContext.OutsideErrorEvent);
}

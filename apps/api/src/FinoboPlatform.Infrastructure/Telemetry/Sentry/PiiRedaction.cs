using System.Text.Json.Nodes;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>
/// The generic deep walk that applies the PII/KYC redaction rules — GDPR-relevant Danish
/// consumer-credit data. See <c>docs/api/shared/telemetry/sentry/pii-scrubber.md</c>.
/// </summary>
public static class PiiRedaction
{
    /// <summary>Sentry's own server-side redaction placeholder — same convention.</summary>
    public const string Filtered = "[Filtered]";

    private const int MaxDepth = 20;

    // The breadcrumbs on an error event get every rule, as all breadcrumbs do.
    private const string BreadcrumbsKey = "breadcrumbs";

    private static volatile PiiRedactionRules? _rules;

    /// <summary>Loads the rules, so a missing or malformed rules file stops the host at startup.</summary>
    public static void EnsureRulesLoaded() => _rules ??= PiiRedactionRules.Load();

    // A host that skipped the startup load fails here on every payload, and the scrubber drops each one.
    /// <summary>The rules, loaded once for every scrubber.</summary>
    internal static PiiRedactionRules Rules =>
        _rules ?? throw new InvalidOperationException("The redaction rules were never loaded; call EnsureRulesLoaded at startup.");

    /// <summary>The payload rebuilt with every rule applied, for anything but an error event; the input untouched.</summary>
    /// <returns>The rebuilt tree, or <c>null</c> where the payload was null.</returns>
    public static JsonNode? Scrub(JsonNode? payload) => ScrubNode(payload, depth: 0, RedactionContext.OutsideErrorEvent);

    /// <summary>
    /// An error event rebuilt: its own fields keep personal data and lose the always tier, its breadcrumbs
    /// lose everything <see cref="Scrub"/> filters.
    /// </summary>
    /// <returns>The rebuilt tree, or <c>null</c> where the payload was null.</returns>
    public static JsonNode? ScrubErrorEvent(JsonNode? payload) => ScrubNode(payload, depth: 0, RedactionContext.ErrorEvent);

    private static JsonNode? ScrubNode(JsonNode? node, int depth, RedactionContext context)
    {
        if (node is null)
        {
            return null;
        }

        if (node is JsonValue value)
        {
            return value.TryGetValue<string>(out var text)
                ? JsonValue.Create(Rules.ScrubString(text, context))
                : value.DeepClone();
        }

        if (depth >= MaxDepth)
        {
            return JsonValue.Create(Filtered);
        }

        return node is JsonArray array
            ? ScrubArray(array, depth, context)
            : ScrubObject((JsonObject)node, depth, context);
    }

    // A query string in any other shape is filtered whole; only its string form keeps the names.
    private static JsonValue? ScrubQuery(JsonNode? entry, RedactionContext context) =>
        entry switch
        {
            null => null,
            JsonValue value when value.TryGetValue<string>(out var query) => JsonValue.Create(Rules.ScrubQuery(query, context)),
            _ => JsonValue.Create(Filtered),
        };

    private static JsonArray ScrubArray(JsonArray source, int depth, RedactionContext context)
    {
        var scrubbed = new JsonArray();
        foreach (var entry in source)
        {
            scrubbed.Add(ScrubNode(entry, depth + 1, context));
        }

        return scrubbed;
    }

    private static JsonObject ScrubObject(JsonObject source, int depth, RedactionContext context)
    {
        var scrubbed = new JsonObject();
        foreach (var (key, entry) in source)
        {
            var entryContext = depth == 0 && key == BreadcrumbsKey ? RedactionContext.OutsideErrorEvent : context;
            scrubbed[key] = Rules.IsSensitiveKey(key, entryContext) ? JsonValue.Create(Filtered)
                : Rules.IsQueryKey(key) ? ScrubQuery(entry, entryContext)
                : ScrubNode(entry, depth + 1, entryContext);
        }

        return scrubbed;
    }
}

using System.Buffers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>
/// Applies <see cref="PiiRedaction"/> to every error event sent to Sentry, as <c>BeforeSend</c>. See
/// <c>docs/api/shared/telemetry/sentry/pii-scrubber.md</c>.
/// </summary>
public static class SentryPiiScrubber
{
    /// <summary>
    /// Reader nesting depth. The default of 64 is below what <see cref="Utf8JsonWriter"/> emits, so the
    /// reader would drop a payload the SDK wrote before the walk could truncate it.
    /// </summary>
    private const int MaxJsonDepth = 1000;

    private static readonly JsonDocumentOptions ReaderOptions = new() { MaxDepth = MaxJsonDepth };

    /// <summary>Redacts an outgoing error event, keeping personal data in its own fields, or drops it if redaction fails.</summary>
    public static SentryEvent? ScrubEvent(SentryEvent sentryEvent) =>
        Scrub(sentryEvent, Serialize, PiiRedaction.ScrubErrorEvent, SentryEvent.FromJson);

    /// <summary>
    /// The redaction round trip, <c>internal</c> and parameterised on the serializer so a test can reach
    /// the fail-closed branch.
    /// </summary>
    /// <returns>The redacted payload, or <c>null</c> where redaction itself failed.</returns>
    internal static T? Scrub<T>(
        T payload,
        Func<T, JsonNode> serialize,
        Func<JsonNode?, JsonNode?> redact,
        Func<JsonElement, T> fromJson)
        where T : class
    {
        try
        {
            var scrubbed = redact(serialize(payload));
            return fromJson(Deserialize(scrubbed));
        }
        // Nothing is logged here: this runs inside Sentry's own send pipeline, so a log
        // line would recurse through it.
#pragma warning disable CA1031 // Fail closed: dropping the payload beats shipping an unredacted one.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private static JsonNode Serialize(ISentryJsonSerializable payload)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            payload.WriteTo(writer, logger: null);
        }

        return JsonNode.Parse(buffer.WrittenSpan, nodeOptions: null, ReaderOptions)
            ?? throw new InvalidOperationException("Sentry payload serialized to JSON null.");
    }

    private static JsonElement Deserialize(JsonNode? scrubbed)
    {
        using var document = JsonDocument.Parse(
            scrubbed?.ToJsonString()
                ?? throw new InvalidOperationException("Redaction produced no Sentry payload."),
            ReaderOptions);

        // Clone detaches the element from the document being disposed here.
        return document.RootElement.Clone();
    }
}

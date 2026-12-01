using System.Globalization;
using System.Text.RegularExpressions;
using OpenTelemetry.Logs;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>Applies the PII rules to a log record with the calls <see cref="SentrySpanScrubber"/> makes. See <c>docs/api/shared/telemetry/sentry/logs.md</c>.</summary>
internal static partial class SentryLogScrubber
{
    /// <summary>The attribute <c>Microsoft.Extensions.Logging</c> puts a line's message template under.</summary>
    internal const string TemplateKey = "{OriginalFormat}";

    /// <summary>
    /// Scrubs the record's attributes, writes its message from the scrubbed values, and replaces its exception with
    /// scrubbed attributes.
    /// </summary>
    /// <exception cref="Exception">Any exception a value or the exception throws while it is read.</exception>
    internal static void Scrub(LogRecord record)
    {
        var rules = PiiRedaction.Rules;
        var rawAttributes = record.Attributes ?? [];
        var scrubbedAttributes = rawAttributes
            .Select(attribute => KeyValuePair.Create(attribute.Key, SentrySpanScrubber.ScrubAttribute(rules, attribute.Key, attribute.Value)))
            .ToList();

        // The template's own text gets the value rules too, since one built by interpolation carries its values as text.
        // A line logged without a template has only its text.
        record.FormattedMessage = rawAttributes.FirstOrDefault(attribute => attribute.Key == TemplateKey).Value is string template
            ? Render(ScrubText(rules, template), scrubbedAttributes)
            : ScrubText(rules, record.FormattedMessage ?? record.Body);

        if (record.Exception is { } exception)
        {
            scrubbedAttributes.AddRange(ExceptionAttributes(rules, exception));
            record.Exception = null;
        }

        record.Attributes = scrubbedAttributes;
    }

    // Under the names the OTLP exporter would otherwise write from the raw exception.
    private static KeyValuePair<string, object?>[] ExceptionAttributes(PiiRedactionRules rules, Exception exception) =>
    [
        KeyValuePair.Create<string, object?>("exception.type", ScrubText(rules, exception.GetType().FullName)),
        KeyValuePair.Create<string, object?>("exception.message", ScrubText(rules, exception.Message)),
        KeyValuePair.Create<string, object?>("exception.stacktrace", ScrubText(rules, exception.ToString())),
    ];

    private static string Render(string template, List<KeyValuePair<string, object?>> values) =>
        Placeholders().Replace(template, placeholder => placeholder.Value switch
        {
            "{{" => "{",
            "}}" => "}",
            _ => Fill(values, placeholder.Groups["name"].Value, placeholder.Groups["format"].Value),
        });

    // A placeholder whose value the line does not carry stays filtered rather than showing its name.
    private static string Fill(List<KeyValuePair<string, object?>> values, string name, string format) =>
        values.FindIndex(value => value.Key == name) is var index and >= 0
            ? string.Format(CultureInfo.InvariantCulture, $"{{0{format}}}", values[index].Value ?? "(null)")
            : PiiRedaction.Filtered;

    private static string ScrubText(PiiRedactionRules rules, string? text) =>
        rules.ScrubString(text ?? string.Empty, RedactionContext.OutsideErrorEvent);

    // A doubled brace is a literal one; a placeholder is {Name}, {Name,alignment}, {Name:format} or both, as in a message template.
    [GeneratedRegex(@"\{\{|\}\}|\{(?<name>[^{},:]+)(?<format>[,:][^{}]*)?\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholders();
}

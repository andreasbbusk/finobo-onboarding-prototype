using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace FinoboPlatform.Core.Email;

/// <summary>An embedded <c>Email/Templates/*.html</c> mail: a title element for the subject, then the body. See <c>docs/api/shared/email.md</c>.</summary>
public sealed partial class EmailTemplate
{
    private const string ResourcePrefix = "EmailTemplates/";

    private static readonly Assembly Source = typeof(EmailTemplate).Assembly;

    private static readonly ConcurrentDictionary<string, EmailTemplate> Loaded = new(StringComparer.Ordinal);

    private readonly string _subject;
    private readonly string _body;

    private EmailTemplate(string name, string subject, string body)
    {
        Name = name;
        _subject = subject;
        _body = body;
        Placeholders = Placeholder().Matches(subject + body)
            .Select(match => match.Groups["name"].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The file name without its extension.</summary>
    public string Name { get; }

    /// <summary>Every placeholder the subject and body use, each of which a render must fill.</summary>
    public IReadOnlySet<string> Placeholders { get; }

    /// <summary>The name of every template the assembly carries.</summary>
    public static IReadOnlyList<string> Names { get; } =
        [.. Source.GetManifestResourceNames()
            .Where(resource => resource.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            .Select(resource => resource[ResourcePrefix.Length..])
            .Order(StringComparer.Ordinal)];

    /// <summary>The template named <paramref name="name"/>, parsed once and cached.</summary>
    /// <exception cref="InvalidOperationException">No such template, or it is malformed.</exception>
    public static EmailTemplate Load(string name) => Loaded.GetOrAdd(name, Parse);

    /// <summary>Fills every placeholder with its HTML-encoded value.</summary>
    /// <param name="values">Exactly the template's <see cref="Placeholders"/>, no more and no fewer.</param>
    /// <exception cref="InvalidOperationException">A placeholder is left unfilled, or a value has no placeholder.</exception>
    public RenderedEmail Render(IReadOnlyDictionary<string, string> values)
    {
        RequireExactlyThePlaceholders(values);
        return new RenderedEmail(WebUtility.HtmlDecode(Fill(_subject, values)), Fill(_body, values));
    }

    private void RequireExactlyThePlaceholders(IReadOnlyDictionary<string, string> values)
    {
        var missing = Placeholders.Where(placeholder => !values.ContainsKey(placeholder)).ToList();
        var unknown = values.Keys.Where(key => !Placeholders.Contains(key)).ToList();

        if (missing.Count > 0 || unknown.Count > 0)
        {
            throw new InvalidOperationException(
                $"Email template '{Name}' rendered with missing [{string.Join(", ", missing)}] "
                + $"and unknown [{string.Join(", ", unknown)}] placeholders.");
        }
    }

    private static string Fill(string text, IReadOnlyDictionary<string, string> values) =>
        Placeholder().Replace(text, match => WebUtility.HtmlEncode(values[match.Groups["name"].Value]));

    private static EmailTemplate Parse(string name)
    {
        var text = Read(name);

        if (HasStrayBraces(text))
        {
            throw new InvalidOperationException($"Email template '{name}' has a malformed placeholder; use {{{{name}}}}.");
        }

        var title = Title().Match(text);
        if (!title.Success)
        {
            throw new InvalidOperationException($"Email template '{name}' does not open with a title element holding its subject.");
        }

        return new EmailTemplate(name, title.Groups["subject"].Value, text[title.Length..].Trim());
    }

    // A typo such as {{ code }} or {{code} would otherwise reach the recipient verbatim.
    private static bool HasStrayBraces(string text)
    {
        var literal = Placeholder().Replace(text, string.Empty);
        return literal.Contains("{{", StringComparison.Ordinal) || literal.Contains("}}", StringComparison.Ordinal);
    }

    private static string Read(string name)
    {
        using var stream = Source.GetManifestResourceStream(ResourcePrefix + name)
            ?? throw new InvalidOperationException($"No email template named '{name}' is embedded in {Source.GetName().Name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"\{\{(?<name>[A-Za-z][A-Za-z0-9]*)\}\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\A\s*<title>(?<subject>[^<]*)</title>")]
    private static partial Regex Title();
}

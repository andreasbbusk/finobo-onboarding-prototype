using System.Collections.Frozen;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FinoboPlatform.Core;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>The rules in <c>apps/api/pii-redaction.json</c>, each regex compiled once. See <c>docs/api/shared/telemetry/sentry/pii-scrubber.md</c>.</summary>
internal sealed partial class PiiRedactionRules
{
    private const string FileName = "pii-redaction.json";

    private const char KelvinSign = '\u212A';

    private const char LongS = '\u017F';

    // Two decodes read a value encoded twice, as a URL carried inside another URL's query is.
    private const int MaxDecodes = 2;

    // Strict, so a misspelt, mis-cased, duplicated or missing field stops the host instead of dropping a rule.
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private readonly KeySet _alwaysKeys;
    private readonly KeySet _personalKeys;
    private readonly FrozenSet<string> _queryKeys;
    private readonly FrozenDictionary<RedactionContext, CompiledValueRule[]> _valueRules;

    private PiiRedactionRules(RulesFile file)
    {
        _alwaysKeys = new KeySet(
            RequireNormalizedKeys(file.Keys.Exact.Always, "keys.exact.always"),
            CompileKeyPatterns(file.Keys.Patterns.Always, "keys.patterns.always"));
        _personalKeys = new KeySet(
            RequireNormalizedKeys(file.Keys.Exact.Personal, "keys.exact.personal"),
            CompileKeyPatterns(file.Keys.Patterns.Personal, "keys.patterns.personal"));
        _queryKeys = RequireNormalizedKeys(file.Keys.Queries, "keys.queries");
        var valueRules = RequireNonEmpty(file.Values, "values")
            .Select(rule => (
                Pattern: Compile(rule.Pattern, rule.Flags),
                Replacement: rule.Replacement,
                Tier: RequireTier(rule.Tier)))
            .ToList();

        CompiledValueRule[] InTier(RuleTier tier) =>
            [.. valueRules.Where(rule => rule.Tier == tier).Select(rule => new CompiledValueRule(rule.Pattern, rule.Replacement))];

        // The always tier runs first, so a personal match cannot swallow a secret the always tier would find.
        var alwaysTierRules = InTier(RuleTier.Always);
        _valueRules = new Dictionary<RedactionContext, CompiledValueRule[]>
        {
            [RedactionContext.OutsideErrorEvent] = [.. alwaysTierRules, .. InTier(RuleTier.Personal)],
            [RedactionContext.ErrorEvent] = alwaysTierRules,
        }.ToFrozenDictionary();
    }

    /// <summary>A rule's tier: whether it also applies in an error event's own fields.</summary>
    private enum RuleTier
    {
        Always,
        Personal,
    }

    /// <summary>The rules embedded in this assembly.</summary>
    internal static PiiRedactionRules Load()
    {
        using var stream = typeof(PiiRedactionRules).Assembly.GetManifestResourceStream(FileName)
            ?? throw new InvalidOperationException($"{FileName} is not embedded in FinoboPlatform.Infrastructure.");
        return Parse(stream);
    }

    /// <summary>The rules in <paramref name="json"/>; throws on a file the host must not run with.</summary>
    internal static PiiRedactionRules Parse(Stream json) =>
        new(JsonSerializer.Deserialize<RulesFile>(json, SerializerOptions)
            ?? throw new JsonException($"{FileName} holds null instead of the rules."));

    /// <summary>True when a value under this key must not ship in <paramref name="context"/>.</summary>
    internal bool IsSensitiveKey(string key, RedactionContext context)
    {
        var normalized = NormalizeKey(key);
        return _alwaysKeys.Matches(normalized)
            || (context == RedactionContext.OutsideErrorEvent && _personalKeys.Matches(normalized));
    }

    /// <summary>True when the string under this key is a query string, whose values never leave the process.</summary>
    internal bool IsQueryKey(string key) => _queryKeys.Contains(NormalizeKey(key));

    /// <summary>The query string as it may ship in <paramref name="context"/>. See <c>docs/api/shared/telemetry/sentry/pii-scrubber.md</c>.</summary>
    internal string ScrubQuery(string query, RedactionContext context)
    {
        var parameters = query.StartsWith('?') ? query[1..] : query;
        var scrubbed = string.Join('&', parameters.Split('&').Select(part => ScrubQueryPart(part, context)));
        return parameters.Length < query.Length ? $"?{scrubbed}" : scrubbed;
    }

    /// <summary>Redacts PII embedded in free text, applying the value rules to it and to each percent-decoded form.</summary>
    internal string ScrubString(string value, RedactionContext context)
    {
        // The rules run before each decode too: a decoded %20 or %26 would otherwise end a secret's value early.
        var text = ApplyValueRules(value, context);
        for (var decodes = 0; decodes < MaxDecodes && PercentEscapes().IsMatch(text); decodes++)
        {
            text = ApplyValueRules(PercentEscapes().Replace(text, DecodeUtf8), context);
        }

        // Text still encoded could hide a value the rules cannot read, so none of it ships.
        return PercentEscapes().IsMatch(text) ? PiiRedaction.Filtered : text;
    }

    private string ScrubQueryPart(string part, RedactionContext context)
    {
        var equals = part.IndexOf('=');
        if (equals < 0)
        {
            return context == RedactionContext.ErrorEvent || part.Length == 0
                ? ScrubString(part, context)
                : PiiRedaction.Filtered;
        }

        // Judged as it ships: an encoded name is a key only once decoded, and one still encoded hides its key.
        var name = ScrubString(part[..equals], context);
        var keepValue = context == RedactionContext.ErrorEvent
            && !IsSensitiveKey(name, context)
            && !name.Contains(PiiRedaction.Filtered, StringComparison.Ordinal);
        return $"{name}={(keepValue ? ScrubString(part[(equals + 1)..], context) : PiiRedaction.Filtered)}";
    }

    private string ApplyValueRules(string text, RedactionContext context) =>
        _valueRules[context].Aggregate(text, (current, rule) => rule.Pattern.Replace(current, rule.Replacement));

    // A run of escapes is one UTF-8 byte sequence, so an encoded multi-byte character decodes whole.
    private static string DecodeUtf8(Match run) =>
        Encoding.UTF8.GetString(Convert.FromHexString(run.Value.Replace("%", "", StringComparison.Ordinal)));

    // Kelvin and long s first: the secrets-in-prose rule reads them as k and s.
    private static string NormalizeKey(string key) =>
        NotAsciiLetterOrDigitPattern().Replace(key.Replace(KelvinSign, 'k').Replace(LongS, 's'), string.Empty).ToLowerInvariant();

    // An exact or query key is compared after normalization, so one written any other way would never match.
    private static FrozenSet<string> RequireNormalizedKeys(IReadOnlyList<string> keys, string path) =>
        RequireNonEmpty(keys, path)
            .Select(key => key == NormalizeKey(key)
                ? key
                : throw new InvalidOperationException(
                    $"{FileName} lists the key '{key}', which never matches; write it as '{NormalizeKey(key)}'."))
            .ToFrozenSet(StringComparer.Ordinal);

    private static Regex CompileKeyPatterns(IReadOnlyList<string> patterns, string path)
    {
        // A pattern that does not parse alone, such as one closing the group it is joined in, stops the load.
        foreach (var pattern in RequireNonEmpty(patterns, path))
        {
            _ = new Regex(pattern, RegexOptions.CultureInvariant);
        }

        return Compile(
            string.Join('|', patterns.Select(pattern => $"(?:{RequireMatchableKeyPattern(pattern)})")),
            flags: "");
    }

    // A literal upper-case letter, `_` or `-` never matches a normalized key.
    // Inside a character class or an escape such as \x41 they are regex syntax, so those are set aside first.
    private static string RequireMatchableKeyPattern(string pattern) =>
        KeyPatternSyntax().Replace(pattern, "$1").Any(character => character is (>= 'A' and <= 'Z') or '_' or '-')
            ? throw new InvalidOperationException(
                $"{FileName} lists the key pattern '{pattern}', whose literal upper-case letter, '_' or '-' a normalized key never holds.")
            : pattern;

    // Only these exact spellings load; any other tier, even a near miss, stops the host.
    private static RuleTier RequireTier(string tier) => tier switch
    {
        "always" => RuleTier.Always,
        "personal" => RuleTier.Personal,
        _ => throw new InvalidOperationException($"{FileName} has the tier '{tier}'; only 'always' and 'personal' are supported."),
    };

    private static IReadOnlyList<T> RequireNonEmpty<T>(IReadOnlyList<T> rules, string path) =>
        rules.Count > 0 ? rules : throw new InvalidOperationException($"{FileName} has no {path}.");

    // The match timeout is a backstop for a pattern that backtracks without end: it throws, and the scrubber drops the payload.
    private static Regex Compile(string pattern, string flags) =>
        new(pattern, flags.Aggregate(RegexOptions.Compiled | RegexOptions.CultureInvariant, AddSinglelineFlag), Timeouts.PiiRedactionMatch);

    // Only s is read, at most once, so a mistyped or repeated flag stops the host instead of going unnoticed.
    private static RegexOptions AddSinglelineFlag(RegexOptions options, char flag) =>
        flag != 's'
            ? throw new InvalidOperationException($"{FileName} uses the regex flag '{flag}'; only 's' is supported.")
            : options.HasFlag(RegexOptions.Singleline)
                ? throw new InvalidOperationException($"{FileName} uses the regex flag 's' twice in one rule.")
                : options | RegexOptions.Singleline;

    [GeneratedRegex("[^A-Za-z0-9]", RegexOptions.CultureInvariant)]
    private static partial Regex NotAsciiLetterOrDigitPattern();

    // A character class or a letter escape, which may hold an upper-case letter or `-` as syntax.
    // An escaped other character is a literal, so group 1 keeps it.
    [GeneratedRegex(@"\[(?:\\.|[^\]\\])*\]|\\(?:u[0-9A-Fa-f]{4}|x[0-9A-Fa-f]{2}|[A-Za-z]|(.))", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPatternSyntax();

    [GeneratedRegex("(?:%[0-9A-Fa-f]{2})+", RegexOptions.CultureInvariant)]
    private static partial Regex PercentEscapes();

    private sealed record CompiledValueRule(Regex Pattern, string Replacement);

    private sealed record KeySet(FrozenSet<string> Exact, Regex Pattern)
    {
        internal bool Matches(string normalizedKey) => Exact.Contains(normalizedKey) || Pattern.IsMatch(normalizedKey);
    }

    private sealed record RulesFile(KeyRules Keys, IReadOnlyList<ValueRule> Values);

    private sealed record KeyRules(TieredKeys Exact, IReadOnlyList<string> Queries, TieredKeys Patterns);

    private sealed record TieredKeys(IReadOnlyList<string> Always, IReadOnlyList<string> Personal);

    private sealed record ValueRule(string Tier, string Pattern, string Flags, string Replacement);
}

using System.Text.RegularExpressions;

namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>Cleans browser-supplied values before they become properties.</summary>
internal static partial class LeadValue
{
    private const string CampaignParameterPrefix = "utm_";

    // Google's cross-domain linker carries the analytics cookies, so it needs statistics consent.
    private const string LinkerParameter = "_gl";

    // An unfilled ad URL template or a stringified undefined leaves this text, which Google and Meta reject as an id.
    private static readonly string[] TemplateTexts = ["undefined", "null"];

    // Control characters go first, so a tag or a protocol split by one is still removed.
    private static readonly Regex[] Markup = [ControlCharacter(), HtmlTag(), ScriptProtocol(), EventHandler(), ZeroWidth()];

    /// <summary>The tracking id, or <see langword="null"/> where it is a literal <c>undefined</c> or <c>null</c>.</summary>
    internal static string? TrackingId(string? value) =>
        TemplateTexts.Contains(value?.Trim(), StringComparer.OrdinalIgnoreCase) ? null : value;

    /// <summary>
    /// The value without control characters, HTML tags, <c>javascript:</c>, <c>on...=</c> handlers or zero-width
    /// characters.
    /// </summary>
    internal static string? PlainText(string? value) =>
        value is null ? null : Markup.Aggregate(value, (text, pattern) => pattern.Replace(text, string.Empty));

    // An allowlist, as any other parameter can carry a click id: gclid, fbclid, msclkid, _hsenc and more.
    /// <summary>
    /// The page URL where it is an absolute http or https one, otherwise <see langword="null"/>; without marketing
    /// consent only its scheme, host, path and <c>utm_*</c> parameters, without statistics consent no <c>_gl</c>.
    /// </summary>
    internal static string? PageUrl(string? value, bool marketingConsent, bool statisticsConsent)
    {
        if (value?.Trim() is not { Length: > 0 } trimmed
            || !Uri.TryCreate(trimmed, UriKind.Absolute, out var url)
            || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        if (!marketingConsent)
        {
            return CampaignOnly(url);
        }

        return statisticsConsent ? trimmed : WithoutLinker(url);
    }

    private static string CampaignOnly(Uri url)
    {
        var page = url.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
        var campaign = Parameters(url)
            .Where(parameter => parameter.StartsWith(CampaignParameterPrefix, StringComparison.OrdinalIgnoreCase));

        return string.Join('&', campaign) is { Length: > 0 } query ? $"{page}?{query}" : page;
    }

    private static string WithoutLinker(Uri url)
    {
        var kept = Parameters(url)
            .Where(parameter => !parameter.Split('=')[0].Equals(LinkerParameter, StringComparison.OrdinalIgnoreCase));

        return new UriBuilder(url) { Query = string.Join('&', kept) }.Uri.AbsoluteUri;
    }

    private static string[] Parameters(Uri url) => url.Query.TrimStart('?').Split('&');

    [GeneratedRegex(@"[\x00-\x1F\x7F]")]
    private static partial Regex ControlCharacter();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex HtmlTag();

    [GeneratedRegex("javascript:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ScriptProtocol();

    [GeneratedRegex(@"on[A-Za-z0-9_]+\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EventHandler();

    [GeneratedRegex(@"[\u200B-\u200D\uFEFF]")]
    private static partial Regex ZeroWidth();
}

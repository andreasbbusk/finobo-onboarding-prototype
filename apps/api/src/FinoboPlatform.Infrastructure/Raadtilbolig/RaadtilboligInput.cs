using System.Text.RegularExpressions;

namespace FinoboPlatform.Infrastructure.Raadtilbolig;

/// <summary>The queries and slugs Raadtilbolig takes without refusing them.</summary>
internal static partial class RaadtilboligInput
{
    // No address is this long, and far longer input buys a 414 from the provider.
    private const int MaxLength = 200;

    /// <summary>Whether the query holds only what an address holds, with at least one letter or digit.</summary>
    internal static bool AcceptsQuery(string query) => Accepts(query, QueryCharacters);

    /// <summary>Whether the slug is in the alphabet of the slugs the provider issues.</summary>
    internal static bool AcceptsSlug(string slug) => Accepts(slug, SlugCharacters);

    private static bool Accepts(string input, Regex characters) =>
        input.Length <= MaxLength && characters.IsMatch(input) && input.Any(char.IsLetterOrDigit);

    // The provider refuses some characters with a 4xx, so only what an address holds is let through.
    // \p{M} keeps a decomposed accent, and the escapes are ´ ‘ ’ – ½, which addresses and phones use.
    [GeneratedRegex(@"^[\p{L}\p{M}\d\s.,'`&()\u00B4\u2018\u2019\u2013\u00BD-]+$")]
    private static partial Regex QueryCharacters { get; }

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex SlugCharacters { get; }
}

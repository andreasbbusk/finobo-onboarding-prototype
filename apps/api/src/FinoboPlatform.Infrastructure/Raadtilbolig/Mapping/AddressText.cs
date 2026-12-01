using System.Globalization;
using System.Text.RegularExpressions;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

/// <summary>
/// Reads an address out of the two forms the provider sends it in, and writes the
/// display line back. Nothing here re-cases a value that came from the display text.
/// </summary>
internal static partial class AddressText
{
    /// <summary>
    /// <c>street, 1234 city</c>. The leading group is greedy, so a street carrying a
    /// comma of its own splits on the <em>last</em> one.
    /// </summary>
    [GeneratedRegex(@"^(.+),\s*(\d{4})\s+(.+)$")]
    private static partial Regex DisplayLine { get; }

    /// <summary>A slug segment that is a postcode.</summary>
    [GeneratedRegex(@"^\d{4}$")]
    private static partial Regex SlugPostcode { get; }

    /// <summary>Reads the provider's display text, keeping its casing and its Danish characters.</summary>
    /// <returns>The address, or <c>null</c> where the text is not a display line.</returns>
    internal static ParsedAddress? ParseDisplayLine(string text)
    {
        var match = DisplayLine.Match(text.Trim());
        if (!match.Success)
        {
            return null;
        }

        var street = match.Groups[1].Value.Trim();
        var city = match.Groups[3].Value.Trim();
        var zipCode = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);

        return street.Length == 0 || city.Length == 0 ? null : new ParsedAddress(street, zipCode, city);
    }

    /// <summary>
    /// Reads a slug like <c>njalsgade-21-2300-kobenhavn-s</c>. The postcode is the last four-digit segment, since a
    /// house or door number can have four too. It needs a part on both sides, which rejects half an address.
    /// </summary>
    /// <returns>The address, or <c>null</c> where the slug is not one.</returns>
    internal static ParsedAddress? ParseSlug(string slug)
    {
        var parts = slug.Split('-', StringSplitOptions.RemoveEmptyEntries);
        var zipIndex = Array.FindLastIndex(parts, SlugPostcode.IsMatch);
        if (zipIndex <= 0 || zipIndex >= parts.Length - 1)
        {
            return null;
        }

        var street = string.Join(' ', parts[..zipIndex]);
        var city = string.Join(' ', parts[(zipIndex + 1)..].Select(CityPart));

        return street.Length == 0 || city.Length == 0
            ? null
            : new ParsedAddress(street, int.Parse(parts[zipIndex], CultureInfo.InvariantCulture), city);
    }

    /// <summary>The display line for an address parsed out of provider text — no re-casing.</summary>
    internal static string Compose(ParsedAddress address) =>
        string.Create(CultureInfo.InvariantCulture, $"{address.Street}, {address.ZipCode} {address.City}");

    /// <summary>The display line for an address parsed out of a slug, which has to be cased.</summary>
    internal static string ComposeCased(ParsedAddress address) =>
        Compose(address with { Street = TitleCase(address.Street) });

    /// <summary>A slug street, cased for display.</summary>
    internal static string TitleCase(string street) =>
        string.Join(' ', street.Split(' ').Select(TitleCaseWord));

    // A segment of one or two letters is a compass suffix — NV, NØ — rather than a word.
    private static string CityPart(string part) =>
        part.Length <= 2 ? part.ToUpperInvariant() : TitleCaseWord(part);

    private static string TitleCaseWord(string word) =>
        word.Length == 0
            ? word
            // CA1308 is about comparison keys; this is display casing (KOBENHAVN becomes Kobenhavn), and the
            // module's only comparison is ordinal-ignore-case.
#pragma warning disable CA1308
            : string.Concat(char.ToUpperInvariant(word[0]), word[1..].ToLowerInvariant());
#pragma warning restore CA1308
}

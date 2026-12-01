using System.Globalization;
using System.Text;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Primitives;

namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>The meeting's subject and body in the consultant's calendar. See <c>docs/api/modules/meetings.md</c>.</summary>
public static class MeetingInvitation
{
    private const string TemplateName = "meeting-invitation";

    private const int NameLength = 60;

    /// <summary>The invitation for <paramref name="attendee"/>, with their names cleaned and their phone spaced.</summary>
    public static RenderedEmail For(MeetingAttendee attendee)
    {
        ArgumentNullException.ThrowIfNull(attendee);

        var invitation = EmailTemplate.Load(TemplateName).Render(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["customerFirstName"] = CleanName(attendee.FirstName),
            ["customerLastName"] = CleanName(attendee.LastName),
            ["customerPhone"] = ContactPhone.Spaced(attendee.Phone),
        });

        // A name cleaned away leaves the subject's separator and a double space behind.
        var subject = string.Join(' ', invitation.Subject.Split(' ', StringSplitOptions.RemoveEmptyEntries)).TrimEnd(' ', '/');

        return invitation with { Subject = subject };
    }

    /// <summary>Only <paramref name="name"/>'s visible letters and their combining marks, spaces, hyphens and apostrophes, at most 60.</summary>
    /// <returns>Empty where none is left.</returns>
    public static string CleanName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var kept = new StringBuilder();
        var canTakeMark = false;

        foreach (var character in name.EnumerateRunes())
        {
            // A mark whose letter was dropped would land on whatever was kept before it.
            var keep = IsKept(character) && (canTakeMark || !IsMark(character));

            if (keep)
            {
                kept.Append(character.ToString());
            }

            canTakeMark = keep && (Rune.IsLetter(character) || IsMark(character));
        }

        return string.Concat(kept.ToString().Trim().EnumerateRunes().Take(NameLength)).TrimEnd();
    }

    // No full stop, so a name spells no web address; U+2019, since a phone's keyboard types it for the apostrophe.
    private static bool IsKept(Rune character) =>
        !DrawsNothing(character)
        && (Rune.IsLetter(character)
            || character.Value is ' ' or '-' or '\'' or '\u2019'
            || IsMark(character));

    private static bool IsMark(Rune character) =>
        Rune.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    // Unicode's default-ignorable letters and marks, the Egyptian hieroglyph blanks and the Khitan filler, so a name cannot be invisible.
    private static bool DrawsNothing(Rune character) =>
        character.Value is 0x034F or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or (>= 0x180B and <= 0x180F) or 0x3164
            or (>= 0xFE00 and <= 0xFE0F) or 0xFFA0 or 0x13441 or 0x13442 or 0x16FE4 or (>= 0xE0100 and <= 0xE01EF);
}

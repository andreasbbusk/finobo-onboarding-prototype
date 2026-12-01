using FinoboPlatform.Core.Modules.Meetings;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Meetings;

/// <summary>The meeting's subject and body in the consultant's calendar, with the customer's name cleaned and phone spaced.</summary>
public sealed class MeetingInvitationTests
{
    /// <summary>A name as typed, and what cleaning leaves of it.</summary>
    public static TheoryData<string, string> Names => new()
    {
        { "Søren Ærø-Østergård", "Søren Ærø-Østergård" },
        { "Jose\u0301 Müller", "Jose\u0301 Müller" },
        { "Anne-Marie", "Anne-Marie" },
        { "Åse", "Åse" },
        { "O'Brien", "O'Brien" },
        { "O\u2019Brien", "O\u2019Brien" },
        { "www.evil.dk", "wwwevildk" },
        { "https://evil.example/login?x=1", "httpsevilexampleloginx" },
        { "R2-D2", "R-D" },
        { "Åse 😀", "Åse" },
        { "  Jr.  ", "Jr" },
        { "\u3164", string.Empty },
        { "\u115F\u1160 \uFFA0", string.Empty },
        { "\U00013441\U00013442", string.Empty },
        { "\u034F", string.Empty },
        { "\u17B4\u180B\U00016FE4\U000E0100", string.Empty },
        { "e\uFE0F", "e" },
        { "e\u0301", "e\u0301" },
        { "1\u0301Anna", "Anna" },
        { "Anna 9\u0301", "Anna" },
        { "Ana1\u0301", "Ana" },
        { "Ana\u3164\u0301", "Ana" },
        { "A\u200D\u0301", "A" },
        { new string('Å', 61) + " Hansen", new string('Å', 60) },
        { string.Concat(Enumerable.Repeat("\U0001D400", 61)), string.Concat(Enumerable.Repeat("\U0001D400", 60)) },
    };

    [Theory]
    [MemberData(nameof(Names))]
    public void A_name_keeps_only_visible_letters_marks_spaces_hyphens_and_apostrophes_up_to_60(string name, string cleaned)
    {
        Assert.Equal(cleaned, MeetingInvitation.CleanName(name));
    }

    [Fact]
    public void The_invitation_names_the_customer_in_the_subject_greets_them_and_states_their_spaced_phone()
    {
        var invitation = MeetingInvitation.For(Attendee("Mary 99", "O'Brien"));

        Assert.Equal("Økonomitjek med Finobo / Mary O'Brien", invitation.Subject);
        Assert.Matches(@">\s*Hej Mary\s*</p>", invitation.Html);
        Assert.Matches(@"på telefonnummer\s+<strong>\+45 22 33 44 55</strong>\.", invitation.Html);
    }

    [Theory]
    [InlineData("1234", "Hansen", "Økonomitjek med Finobo / Hansen")]
    [InlineData("Åse", "😀", "Økonomitjek med Finobo / Åse")]
    [InlineData("😀", "1234", "Økonomitjek med Finobo")]
    [InlineData("\u3164", "Hansen", "Økonomitjek med Finobo / Hansen")]
    public void A_name_cleaned_away_drops_out_of_the_subject(string firstName, string lastName, string subject)
    {
        Assert.Equal(subject, MeetingInvitation.For(Attendee(firstName, lastName)).Subject);
    }

    // HTML collapses the space the empty name leaves, so the greeting reads "Hej".
    [Fact]
    public void A_first_name_cleaned_away_drops_out_of_the_greeting()
    {
        Assert.Matches(@">\s*Hej\s*</p>", MeetingInvitation.For(Attendee("1234", "Hansen")).Html);
    }

    private static MeetingAttendee Attendee(string firstName, string lastName) =>
        new(firstName, lastName, "aase@example.dk", "+4522334455", HasMarketingConsent: true);
}

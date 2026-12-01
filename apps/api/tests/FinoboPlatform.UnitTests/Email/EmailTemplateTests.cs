using System.Net;
using FinoboPlatform.Core.Email;
using Xunit;

namespace FinoboPlatform.UnitTests.Email;

/// <summary>Every embedded template renders fully encoded, and a mismatched render is refused.</summary>
public sealed class EmailTemplateTests
{
    private const string Hostile = "<b>&\"'";

    /// <summary>Every template the Core assembly carries.</summary>
    public static TheoryData<string> Templates => [.. EmailTemplate.Names];

    [Theory]
    [MemberData(nameof(Templates))]
    public void Renders_every_placeholder_encoded_and_none_left(string name)
    {
        var template = EmailTemplate.Load(name);
        var values = template.Placeholders.ToDictionary(placeholder => placeholder, placeholder => Hostile + placeholder);

        var mail = template.Render(values);

        Assert.DoesNotContain("{{", mail.Subject + mail.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("}}", mail.Subject + mail.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(Hostile, mail.Html, StringComparison.Ordinal);
        Assert.NotEmpty(mail.Subject);
        Assert.All(values.Values, value => Assert.True(
            AppearsEncodedInBodyOrPlainInSubject(mail, value),
            $"'{value}' is neither encoded in the body nor plain in the subject."));
    }

    /// <summary>Body placeholders stay encoded. A subject-only placeholder is decoded back to plain text.</summary>
    private static bool AppearsEncodedInBodyOrPlainInSubject(RenderedEmail mail, string value) =>
        mail.Html.Contains(WebUtility.HtmlEncode(value), StringComparison.Ordinal)
        || mail.Subject.Contains(value, StringComparison.Ordinal);

    [Fact]
    public void Ships_the_email_change_template()
    {
        Assert.Contains("email-change-code", EmailTemplate.Names);
    }

    [Fact]
    public void Renders_the_email_change_mail_with_its_danish_copy()
    {
        var mail = EmailTemplate.Load("email-change-code").Render(new Dictionary<string, string>
        {
            ["code"] = "123456",
            ["validForMinutes"] = "15",
        });

        Assert.Equal("Bekræft din nye Finobo-mailadresse", mail.Subject);
        Assert.Equal(
            """
            <p>Du har bedt om at ændre din Finobo-mailadresse til denne adresse.</p>

            <p>Din kode er <strong>123456</strong>. Den udløber om 15 minutter.</p>

            <p>Har du ikke bedt om det, kan du se bort fra denne mail.</p>
            """.ReplaceLineEndings("\n"),
            mail.Html.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Renders_the_current_address_mail_with_its_danish_copy()
    {
        var mail = EmailTemplate.Load("email-change-current-code").Render(new Dictionary<string, string>
        {
            ["code"] = "123456",
            ["validForMinutes"] = "15",
            ["maskedNewAddress"] = "r***@finobo.dk",
        });

        Assert.Equal("Bekræft ændring af din Finobo-mailadresse", mail.Subject);
        Assert.Equal(
            """
            <p>Der er bedt om at ændre mailadressen på din Finobo-konto til r***@finobo.dk.</p>

            <p>Din kode er <strong>123456</strong>. Den udløber om 15 minutter.</p>

            <p>Del aldrig koden med nogen. Finobo vil aldrig bede dig om den.</p>

            <p>Hvis det ikke var dig, skal du ikke bruge koden. Skriv i stedet til account@finobo.dk.</p>
            """.ReplaceLineEndings("\n"),
            mail.Html.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Renders_the_one_time_code_mail_with_its_danish_copy()
    {
        var mail = EmailTemplate.Load("one-time-code").Render(new Dictionary<string, string>
        {
            ["code"] = "48151623",
        });

        Assert.Equal("Din kode til Finobo", mail.Subject);
        Assert.Equal(
            """
            <p>Du har bedt om en kode til at oprette en konto eller nulstille din adgangskode hos Finobo.</p>

            <p>Din kode er <strong>48151623</strong>.</p>

            <p>Har du ikke bedt om det, kan du se bort fra denne mail.</p>
            """.ReplaceLineEndings("\n"),
            mail.Html.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Encodes_the_code_in_the_one_time_code_mail()
    {
        var mail = EmailTemplate.Load("one-time-code").Render(new Dictionary<string, string> { ["code"] = Hostile });

        Assert.Contains($"<strong>{WebUtility.HtmlEncode(Hostile)}</strong>", mail.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(Hostile, mail.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_render_that_leaves_a_placeholder_unfilled()
    {
        var template = EmailTemplate.Load("email-change-code");

        var refusal = Assert.Throws<InvalidOperationException>(
            () => template.Render(new Dictionary<string, string> { ["code"] = "123456" }));

        Assert.Contains("missing [validForMinutes]", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_value_the_template_has_no_placeholder_for()
    {
        var template = EmailTemplate.Load("email-change-code");
        var values = template.Placeholders.ToDictionary(placeholder => placeholder, _ => "1");
        values["cod"] = "123456";

        var refusal = Assert.Throws<InvalidOperationException>(() => template.Render(values));

        Assert.Contains("unknown [cod]", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_template_that_is_not_embedded()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => EmailTemplate.Load("no-such-template"));

        Assert.Contains("no-such-template", refusal.Message, StringComparison.Ordinal);
    }
}

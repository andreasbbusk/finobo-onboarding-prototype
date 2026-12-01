using System.Net;
using FinoboPlatform.Core.Email;
using Xunit;

namespace FinoboPlatform.UnitTests.Email;

/// <summary>Every embedded template renders fully encoded, and a mismatched render is refused.</summary>
public sealed class EmailTemplateTests
{
    private const string Hostile = "<b>&\"'";

    /// <summary>The one template the prototype carries.</summary>
    private const string MeetingInvitation = "meeting-invitation";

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
    public void Refuses_a_render_that_leaves_a_placeholder_unfilled()
    {
        var template = EmailTemplate.Load(MeetingInvitation);
        var values = template.Placeholders.ToDictionary(placeholder => placeholder, _ => "1");
        values.Remove("customerPhone");

        var refusal = Assert.Throws<InvalidOperationException>(() => template.Render(values));

        Assert.Contains("missing [customerPhone]", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_value_the_template_has_no_placeholder_for()
    {
        var template = EmailTemplate.Load(MeetingInvitation);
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

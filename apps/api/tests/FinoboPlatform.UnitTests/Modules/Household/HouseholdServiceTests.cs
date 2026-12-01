using System.Net;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Household;

/// <summary>
/// Invite mail that HTTP never sees: a missing web URL must fail before the mailer
/// runs, the invite goes live only once its mail is delivered, a first name carrying markup must reach the recipient as text, and the subject
/// names the inviter by first name alone. Delivery,
/// the landing href and <c>has_login</c> are the wiring and integration tests.
/// </summary>
public sealed class HouseholdServiceTests
{
    private static readonly HouseholdInvite Invite = new("partner@finobo.dk", "Ane");

    [Fact]
    public async Task CreateAsync_throws_when_no_web_app_url_is_configured()
    {
        var repository = new ScriptedHouseholdRepository();
        var service = new HouseholdService(
            repository,
            new ScriptedEmailClient(),
            new PlusAddressPolicy(PlusAddressMode.RefuseAll),
            inviteLandingUrl: null);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(Guid.NewGuid(), Invite, TestContext.Current.CancellationToken));

        Assert.Empty(repository.Saved);
    }

    [Fact]
    public async Task CreateAsync_makes_the_invite_live_only_after_the_mail_is_delivered()
    {
        var repository = new ScriptedHouseholdRepository();
        var service = SendingService(repository, new ScriptedEmailClient());

        await service.CreateAsync(Guid.NewGuid(), Invite, TestContext.Current.CancellationToken);

        var saved = Assert.Single(repository.Saved);
        Assert.Equal(saved, Assert.Single(repository.MadeLive));
        Assert.Empty(repository.Deleted);
    }

    [Fact]
    public async Task CreateAsync_deletes_the_unmailed_invite_when_the_mail_is_not_delivered()
    {
        var repository = new ScriptedHouseholdRepository();
        var email = new ScriptedEmailClient { Delivery = EmailDelivery.Failed(EmailFailureReasons.HttpError) };
        var service = SendingService(repository, email);

        var error = await Assert.ThrowsAsync<InternalErrorException>(
            () => service.CreateAsync(Guid.NewGuid(), Invite, TestContext.Current.CancellationToken));

        Assert.Equal(HouseholdMessages.SendInviteMailFailed, error.Message);
        var saved = Assert.Single(repository.Saved);
        Assert.Equal(saved, Assert.Single(repository.Deleted));
        Assert.Empty(repository.MadeLive);
    }

    [Fact]
    public async Task CreateAsync_mails_a_first_name_with_markup_as_text()
    {
        const string Phishing = "<a href=\"https://evil.example\">Log in here</a>";
        var email = new ScriptedEmailClient();
        var service = new HouseholdService(
            new ScriptedHouseholdRepository(),
            email,
            new PlusAddressPolicy(PlusAddressMode.RefuseAll),
            new Uri("https://app.finobo.dk/invite"));

        await service.CreateAsync(Guid.NewGuid(), Invite with { FirstName = Phishing }, TestContext.Current.CancellationToken);

        var html = Assert.Single(email.Sent).Html;
        Assert.DoesNotContain(Phishing, html, StringComparison.Ordinal);
        Assert.Contains(WebUtility.HtmlEncode(Phishing), html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_names_the_inviter_by_first_name_in_the_subject()
    {
        var subject = await SendAndReadSubjectAsync(" Bja\nrne\r\n ");

        Assert.Equal("Du er inviteret til en Finobo husholdning af Bjarne", subject);
    }

    private static HouseholdService SendingService(ScriptedHouseholdRepository repository, ScriptedEmailClient email) =>
        new(repository, email, new PlusAddressPolicy(PlusAddressMode.RefuseAll), new Uri("https://app.finobo.dk/invite"));

    private static async Task<string> SendAndReadSubjectAsync(string inviterFirstName)
    {
        var email = new ScriptedEmailClient();
        var service = new HouseholdService(
            new ScriptedHouseholdRepository { InviterFirstName = inviterFirstName },
            email,
            new PlusAddressPolicy(PlusAddressMode.RefuseAll),
            new Uri("https://app.finobo.dk/invite"));

        await service.CreateAsync(Guid.NewGuid(), Invite, TestContext.Current.CancellationToken);

        return Assert.Single(email.Sent).Subject;
    }
}

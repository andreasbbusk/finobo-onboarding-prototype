using System.Globalization;
using System.Text.RegularExpressions;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Auth;

/// <summary>The email change against fakes; codes are read back from the scripted mail.</summary>
public sealed partial class EmailChangeTests
{
    private const string CurrentEmail = "gammel@finobo.dk";

    private const string NewEmail = "ny@finobo.dk";

    private static readonly Guid AccountId = Guid.Parse("11111111-1111-4111-8111-111111111111");

    private static readonly Guid OtherAccountId = Guid.Parse("22222222-2222-4222-8222-222222222222");

    private static readonly DateTimeOffset Now = new(2026, 9, 10, 8, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Start_mails_a_code_to_the_current_address_only_and_opens_a_flow_for_the_new_one()
    {
        var flow = new ChangeFlow();

        var flowId = await flow.Change.StartAsync(AccountId, NewEmail, Cancellation);

        var sent = Assert.Single(flow.Mail.Sent);
        Assert.Equal(CurrentEmail, sent.To);
        Assert.Equal(flowId, flow.Flows.PendingChange!.Id);
        Assert.Equal(NewEmail, flow.Flows.PendingChange.NewValue);
        Assert.Equal(EmailChangeStage.CurrentAddress, flow.Flows.Stage);
        Assert.Equal(AccountId, flow.Flows.Owner);
    }

    [Fact]
    public async Task Start_shows_the_new_address_masked_and_never_in_full()
    {
        var flow = new ChangeFlow();

        await flow.Change.StartAsync(AccountId, NewEmail, Cancellation);

        var sent = Assert.Single(flow.Mail.Sent);
        Assert.Contains(Core.Email.MaskedEmail.Of(NewEmail), sent.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(NewEmail, sent.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_sends_the_code_as_account_mail()
    {
        var flow = new ChangeFlow();

        await flow.Change.StartAsync(AccountId, NewEmail, Cancellation);

        Assert.Equal(EmailKind.Account, Assert.Single(flow.Mail.Sent).Kind);
    }

    [Fact]
    public async Task Start_keys_the_send_on_the_flow_id()
    {
        var flow = new ChangeFlow();

        var flowId = await flow.Change.StartAsync(AccountId, NewEmail, Cancellation);

        Assert.Equal($"email-change-current/{flowId}", Assert.Single(flow.Mail.Sent).IdempotencyKey);
    }

    [Fact]
    public async Task Start_stores_the_codes_digest_and_never_the_code()
    {
        var flow = new ChangeFlow();

        await flow.Change.StartAsync(AccountId, NewEmail, Cancellation);

        var stored = flow.Flows.PendingChange!;
        Assert.Equal(ContactChangeCode.Hash(stored.Id, flow.Code()), stored.SecretHash);
        Assert.DoesNotContain(flow.Code(), stored.SecretHash, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_expires_the_code_at_the_policys_distance_from_now()
    {
        var flow = new ChangeFlow();

        await flow.Change.StartAsync(AccountId, NewEmail, Cancellation);

        Assert.Equal(Now + ContactChangePolicy.CodeTtl, flow.Flows.PendingChange!.ExpiresAt);
    }

    // Pins the literal, since the test above holds for any value of the constant.
    [Fact]
    public void A_mailed_code_is_valid_for_fifteen_minutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(15), ContactChangePolicy.CodeTtl);
    }

    // Otherwise one precomputed table of six-digit codes covers every row.
    [Fact]
    public void The_digest_of_one_code_differs_between_two_flows()
    {
        const string code = "123456";
        var first = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var second = Guid.Parse("44444444-4444-4444-8444-444444444444");

        Assert.NotEqual(ContactChangeCode.Hash(first, code), ContactChangeCode.Hash(second, code));
    }

    // Ten draws, not two: two correct draws collide once in 900 000.
    [Fact]
    public async Task Repeated_starts_draw_different_codes()
    {
        var flow = new ChangeFlow();

        for (var draw = 0; draw < 10; draw++)
        {
            await flow.Change.StartAsync(AccountId, NewEmail, Cancellation);
        }

        var codes = flow.Mail.Sent
            .Select(sent => SixDigits().Match(sent.Html).Value)
            .ToHashSet(StringComparer.Ordinal);

        Assert.True(codes.Count > 1, $"ten starts drew {codes.Count} distinct code(s)");
    }

    [Fact]
    public async Task Start_writes_the_flow_before_it_mails_so_a_dead_provider_leaves_no_live_code()
    {
        var flow = new ChangeFlow();
        flow.Mail.Delivery = EmailDelivery.Failed(EmailFailureReasons.HttpError, 422);

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Change.StartAsync(AccountId, NewEmail, Cancellation));

        Assert.NotNull(flow.Flows.PendingChange);
    }

    [Theory]
    [InlineData(CurrentEmail)]
    [InlineData("GAMMEL@Finobo.DK")]
    public async Task Start_refuses_the_address_the_account_already_holds(string address)
    {
        var flow = new ChangeFlow();

        var refused = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Change.StartAsync(AccountId, address, Cancellation));

        Assert.Equal(AuthModuleMessages.EmailUnchanged, refused.Message);
        Assert.Empty(flow.Mail.Sent);
        Assert.Empty(flow.Flows.Calls);
    }

    [Fact]
    public async Task Start_refuses_an_account_with_no_person_row()
    {
        var flow = new ChangeFlow();
        flow.People.Contact = null;

        await Assert.ThrowsAsync<NotFoundException>(
            () => flow.Change.StartAsync(AccountId, NewEmail, Cancellation));

        Assert.Empty(flow.Mail.Sent);
    }

    [Fact]
    public async Task Start_refuses_a_person_row_with_no_current_address_to_prove()
    {
        var flow = new ChangeFlow();
        flow.People.Contact = new PersonContact(Email: null, Phone: null);

        await Assert.ThrowsAsync<NotFoundException>(
            () => flow.Change.StartAsync(AccountId, NewEmail, Cancellation));

        Assert.Empty(flow.Mail.Sent);
        Assert.Empty(flow.Flows.Calls);
    }

    [Fact]
    public async Task Confirm_current_advances_the_flow_with_a_fresh_code_expiry_and_cap_and_mails_the_new_address()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.Change.StartAsync(AccountId, NewEmail, Cancellation);
        var currentCode = flow.Code();
        flow.Clock.Advance(TimeSpan.FromMinutes(5));

        await flow.Change.ConfirmCurrentAsync(AccountId, flowId, currentCode, Cancellation);

        var sent = flow.Mail.Sent[^1];
        Assert.Equal((NewEmail, $"email-change/{flowId}"), (sent.To, sent.IdempotencyKey));
        Assert.Equal(EmailChangeStage.NewAddress, flow.Flows.Stage);
        Assert.Equal(
            new PendingContactChange(
                flowId,
                NewEmail,
                ContactChangeCode.Hash(flowId, flow.Code()),
                Attempts: 0,
                flow.Clock.GetUtcNow() + ContactChangePolicy.CodeTtl),
            flow.Flows.PendingChange);
        Assert.Empty(flow.Accounts.Addresses);
    }

    [Fact]
    public async Task Confirm_current_answers_502_after_writing_the_advance_when_the_new_address_mail_fails()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.Change.StartAsync(AccountId, NewEmail, Cancellation);
        flow.Mail.Delivery = EmailDelivery.Failed(EmailFailureReasons.HttpError, 422);

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Change.ConfirmCurrentAsync(AccountId, flowId, flow.Code(), Cancellation));

        Assert.Equal(EmailChangeStage.NewAddress, flow.Flows.Stage);
    }

    [Fact]
    public async Task Confirm_current_refuses_a_flow_another_confirm_advanced_first_and_mails_nothing()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.Change.StartAsync(AccountId, NewEmail, Cancellation);
        flow.Flows.LosesAdvance = true;

        var refused = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Change.ConfirmCurrentAsync(AccountId, flowId, flow.Code(), Cancellation));

        Assert.Equal(AuthModuleMessages.InvalidContactChangeCode, refused.Message);
        Assert.Single(flow.Mail.Sent);
    }

    [Fact]
    public async Task Confirm_refuses_a_flow_that_has_not_proved_the_current_address()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.Change.StartAsync(AccountId, NewEmail, Cancellation);

        var refused = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Change.ConfirmAsync(AccountId, flowId, flow.Code(), Cancellation));

        Assert.Equal(AuthModuleMessages.InvalidContactChangeCode, refused.Message);
        Assert.Equal(0, flow.Flows.PendingChange!.Attempts);
        Assert.Empty(flow.Accounts.Addresses);
    }

    [Fact]
    public async Task Confirm_writes_the_directory_mirrors_the_row_and_spends_the_flow()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();

        await flow.Change.ConfirmAsync(AccountId, flowId, flow.Code(), Cancellation);

        Assert.Equal((AccountId, NewEmail), Assert.Single(flow.Accounts.Addresses));
        Assert.Equal((AccountId, NewEmail), Assert.Single(flow.Contacts.MirroredEmails));
        Assert.Null(flow.Flows.PendingChange);
    }

    [Fact]
    public async Task Confirm_writes_the_directory_before_it_mirrors_the_row()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();
        flow.Accounts.Failure = new IdentityFailure(400, "Request_BadRequest");

        await Assert.ThrowsAsync<ConflictException>(
            () => flow.Change.ConfirmAsync(AccountId, flowId, flow.Code(), Cancellation));

        Assert.Empty(flow.Contacts.MirroredEmails);
        Assert.NotNull(flow.Flows.PendingChange);
    }

    [Fact]
    public async Task Confirm_escalates_a_directory_outage_rather_than_calling_it_a_taken_address()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();
        flow.Accounts.Failure = new IdentityFailure(503, null);

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Change.ConfirmAsync(AccountId, flowId, flow.Code(), Cancellation));
    }

    [Fact]
    public async Task Confirm_refunds_the_attempt_when_the_directory_is_down_after_a_correct_code()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();
        flow.Accounts.Failure = new IdentityFailure(503, null);

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Change.ConfirmAsync(AccountId, flowId, flow.Code(), Cancellation));

        Assert.Equal(0, flow.Flows.PendingChange!.Attempts);
    }

    [Fact]
    public async Task Confirm_refunds_the_attempt_when_the_directory_refuses_the_address()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();
        flow.Accounts.Failure = new IdentityFailure(400, "Request_BadRequest");

        await Assert.ThrowsAsync<ConflictException>(
            () => flow.Change.ConfirmAsync(AccountId, flowId, flow.Code(), Cancellation));

        Assert.Equal(0, flow.Flows.PendingChange!.Attempts);
    }

    [Fact]
    public async Task Confirm_refuses_a_wrong_code_and_charges_the_attempt()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Change.ConfirmAsync(AccountId, flowId, Wrong(flow.Code()), Cancellation));

        Assert.Equal(1, flow.Flows.PendingChange!.Attempts);
        Assert.Empty(flow.Accounts.Addresses);
    }

    [Fact]
    public async Task Confirm_refuses_a_flow_that_has_run_out_of_attempts()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();
        flow.Flows.PendingChange = flow.Flows.PendingChange! with { Attempts = ContactChangePolicy.MaxAttempts };

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Change.ConfirmAsync(AccountId, flowId, flow.Code(), Cancellation));

        Assert.Empty(flow.Accounts.Addresses);
    }

    [Fact]
    public async Task Confirm_refuses_a_code_whose_flow_has_expired()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();
        flow.Clock.Advance(ContactChangePolicy.CodeTtl);

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Change.ConfirmAsync(AccountId, flowId, flow.Code(), Cancellation));

        Assert.Empty(flow.Accounts.Addresses);
    }

    // Proves the expiry refusal above is not a wrong code.
    [Fact]
    public async Task Confirm_accepts_the_code_up_to_the_last_instant_before_expiry()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();
        flow.Clock.Advance(ContactChangePolicy.CodeTtl - TimeSpan.FromTicks(1));

        await flow.Change.ConfirmAsync(AccountId, flowId, flow.Code(), Cancellation);

        Assert.Single(flow.Accounts.Addresses);
    }

    [Fact]
    public async Task Confirm_refuses_another_accounts_flow_exactly_as_it_refuses_a_wrong_code()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();

        var stolen = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Change.ConfirmAsync(OtherAccountId, flowId, flow.Code(), Cancellation));
        var wrong = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Change.ConfirmAsync(AccountId, flowId, Wrong(flow.Code()), Cancellation));

        Assert.Equal(wrong.Message, stolen.Message);
        Assert.Equal(AuthModuleMessages.InvalidContactChangeCode, stolen.Message);
        Assert.Empty(flow.Accounts.Addresses);
    }

    // Charging the owner's flow for a stranger's guess would let one caller spend another's.
    [Fact]
    public async Task Confirm_charges_no_attempt_for_a_flow_that_is_not_the_callers()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();

        await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Change.ConfirmAsync(OtherAccountId, flowId, flow.Code(), Cancellation));

        Assert.Equal(0, flow.Flows.PendingChange!.Attempts);
    }

    [Fact]
    public async Task Confirm_refuses_a_flow_id_that_names_nothing()
    {
        var flow = new ChangeFlow();
        await flow.AtNewAddressAsync();

        var refused = await Assert.ThrowsAsync<BadRequestException>(
            () => flow.Change.ConfirmAsync(AccountId, Guid.NewGuid(), flow.Code(), Cancellation));

        Assert.Equal(AuthModuleMessages.InvalidContactChangeCode, refused.Message);
    }

    [Fact]
    public async Task Confirm_refuses_an_account_whose_person_row_went_away_mid_change()
    {
        var flow = new ChangeFlow();
        var flowId = await flow.AtNewAddressAsync();
        flow.Contacts.HasPerson = false;

        await Assert.ThrowsAsync<NotFoundException>(
            () => flow.Change.ConfirmAsync(AccountId, flowId, flow.Code(), Cancellation));

        Assert.NotNull(flow.Flows.PendingChange);
    }

    [GeneratedRegex(@"\d{6}")]
    private static partial Regex SixDigits();

    /// <summary>A different six-digit code.</summary>
    private static string Wrong(string code) =>
        code[0] == '9'
            ? string.Create(CultureInfo.InvariantCulture, $"8{code[1..]}")
            : string.Create(CultureInfo.InvariantCulture, $"9{code[1..]}");

    /// <summary>The subject with every seam it reaches.</summary>
    private sealed class ChangeFlow
    {
        internal ChangeFlow()
        {
            People = new ScriptedPersonContact { Contact = new PersonContact(CurrentEmail, Phone: null) };
            Change = new EmailChange(
                Flows,
                Mail,
                People,
                Contacts,
                Accounts,
                new PlusAddressPolicy(PlusAddressMode.RefuseAll),
                Clock,
                NullLogger<EmailChange>.Instance);
        }

        internal ScriptedEmailChangeFlowRepository Flows { get; } = new();

        internal ScriptedEmailClient Mail { get; } = new();

        internal ScriptedPersonContact People { get; }

        internal RecordingContactMirror Contacts { get; } = new();

        internal ScriptedIdentityProvider Accounts { get; } = new();

        internal MovableClock Clock { get; } = new(Now);

        internal EmailChange Change { get; }

        /// <summary>The code from the last mail sent.</summary>
        internal string Code() => SixDigits().Match(Mail.Sent[^1].Html).Value;

        /// <summary>Starts a change and proves the current address, so the last mail carries the new address's code.</summary>
        internal async Task<Guid> AtNewAddressAsync()
        {
            var flowId = await Change.StartAsync(AccountId, NewEmail, Cancellation);
            await Change.ConfirmCurrentAsync(AccountId, flowId, Code(), Cancellation);

            return flowId;
        }
    }
}

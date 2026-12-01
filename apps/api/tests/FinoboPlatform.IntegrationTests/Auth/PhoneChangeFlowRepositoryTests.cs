using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

using StoredFlow = FinoboPlatform.Infrastructure.Persistence.Entities.AuthFlow;

namespace FinoboPlatform.IntegrationTests.Auth;

/// <summary>The phone-change flow store against Postgres.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PhoneChangeFlowRepositoryTests(PlatformDatabaseFixture database)
{
    private const string NewPhone = "+4522334455";

    // Far off, because every start sweeps expired rows and would take this suite's with it.
    private static readonly DateTimeOffset Expiry = new(2099, 9, 10, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Starting_a_change_writes_a_phone_change_row_for_the_new_number()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();

        Assert.True(await StartAsync(person.AuthUserId, pendingChange));
        var storedFlow = await database.AuthFlowAsync(pendingChange.Id);

        Assert.Equal(
            ("phone_change", person.PersonId, NewPhone, pendingChange.SecretHash, 0, Expiry.UtcDateTime),
            (storedFlow.Kind, storedFlow.PersonId, storedFlow.Subject, storedFlow.SecretHash, storedFlow.Attempts, storedFlow.ExpiresAt));
    }

    [Fact]
    public async Task Starting_a_second_change_replaces_the_one_that_was_open()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var first = PendingChange();
        var second = PendingChange();

        await StartAsync(person.AuthUserId, first);
        await StartAsync(person.AuthUserId, second);

        Assert.False(await database.AuthFlowExistsAsync(first.Id));
        Assert.True(await database.AuthFlowExistsAsync(second.Id));
    }

    [Fact]
    public async Task Starting_and_confirming_a_change_leave_the_same_persons_email_change_and_password_reset_alone()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var emailChange = PendingChange() with { NewValue = "ny@finobo.dk" };
        var reset = new PendingPasswordReset(Guid.NewGuid(), person.PersonId, "ny@finobo.dk", "a-handle", 0, Expiry);
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, emailChange, Cancellation));
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.AdvanceAsync(emailChange, Cancellation));
        await database.InScopeAsync<IPasswordResetFlowRepository, bool>(store => store.StartAsync(reset, Cancellation));

        var phoneChange = PendingChange();

        await StartAsync(person.AuthUserId, phoneChange);
        Assert.Equal(PhoneChangeConfirmation.Written, await ConfirmAsync(person.AuthUserId, phoneChange));

        Assert.Equal("email_change", (await database.AuthFlowAsync(emailChange.Id)).Kind);
        Assert.True(await database.AuthFlowExistsAsync(reset.Id));
    }

    // Postgres refuses a NUL byte in text, so the phone write fails after the flow delete in the same transaction.
    [Fact]
    public async Task A_confirm_whose_phone_write_fails_leaves_the_flow_redeemable()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await StartAsync(person.AuthUserId, pendingChange);

        await Assert.ThrowsAsync<InternalErrorException>(
            () => ConfirmAsync(person.AuthUserId, pendingChange with { NewValue = "+45\0" }));

        Assert.Null((await ContactAsync(person.AuthUserId)).Phone);
        Assert.True(await database.AuthFlowExistsAsync(pendingChange.Id));
    }

    [Fact]
    public async Task A_confirm_of_a_flow_a_restart_replaced_writes_nothing_and_leaves_the_new_flow_live()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var replacedChange = PendingChange();
        var restartedChange = PendingChange() with { NewValue = "+4533445566" };
        await StartAsync(person.AuthUserId, replacedChange);
        await StartAsync(person.AuthUserId, restartedChange);

        Assert.Equal(PhoneChangeConfirmation.FlowGone, await ConfirmAsync(person.AuthUserId, replacedChange));

        Assert.Null((await ContactAsync(person.AuthUserId)).Phone);
        Assert.True(await database.AuthFlowExistsAsync(restartedChange.Id));
    }

    // The second confirm stands in for a concurrent correct code that passed its charge before the first wrote.
    [Fact]
    public async Task Only_the_first_of_two_confirms_of_one_flow_writes()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await StartAsync(person.AuthUserId, pendingChange);

        var firstConfirmation = await ConfirmAsync(person.AuthUserId, pendingChange);
        var secondConfirmation = await ConfirmAsync(person.AuthUserId, pendingChange);

        Assert.Equal(
            (PhoneChangeConfirmation.Written, PhoneChangeConfirmation.FlowGone),
            (firstConfirmation, secondConfirmation));
    }

    // Concurrent starts can leave one person two live rows, and confirming both at once must neither deadlock nor write twice.
    [Fact]
    public async Task Confirming_one_persons_two_flows_at_once_writes_once_and_fails_neither()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        var otherOpenChange = PendingChange() with { NewValue = "+4533445566" };
        await StartAsync(person.AuthUserId, pendingChange);
        await OpenSecondChangeAsync(person.PersonId, otherOpenChange);

        var confirmations = await Task.WhenAll(
            ConfirmAsync(person.AuthUserId, pendingChange),
            ConfirmAsync(person.AuthUserId, otherOpenChange));

        Assert.Equal([PhoneChangeConfirmation.Written, PhoneChangeConfirmation.FlowGone], confirmations.Order());
    }

    [Fact]
    public async Task Confirming_spends_the_callers_other_phone_change_and_leaves_another_persons_alone()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        var theirChange = PendingChange();
        var otherOpenChange = PendingChange();
        await StartAsync(mine.AuthUserId, pendingChange);
        await StartAsync(theirs.AuthUserId, theirChange);
        await OpenSecondChangeAsync(mine.PersonId, otherOpenChange);

        Assert.Equal(PhoneChangeConfirmation.Written, await ConfirmAsync(mine.AuthUserId, pendingChange));

        Assert.False(await database.AuthFlowExistsAsync(otherOpenChange.Id));
        Assert.True(await database.AuthFlowExistsAsync(theirChange.Id));
    }

    [Fact]
    public async Task Another_account_confirming_my_flow_writes_nothing_and_leaves_it_live()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await StartAsync(mine.AuthUserId, pendingChange);

        Assert.Equal(PhoneChangeConfirmation.FlowGone, await ConfirmAsync(theirs.AuthUserId, pendingChange));

        Assert.True(await database.AuthFlowExistsAsync(pendingChange.Id));
        Assert.Null((await ContactAsync(theirs.AuthUserId)).Phone);
    }

    // Deleting the person cascades to its flows, as an erasure mid-change would.
    [Fact]
    public async Task A_confirm_for_an_account_whose_person_row_went_away_reports_no_person()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await StartAsync(person.AuthUserId, pendingChange);
        await database.RunAsServiceRole(services => services.Context().Database.ExecuteSqlAsync(
            $"delete from platform.person where id = {person.PersonId}",
            Cancellation));

        Assert.Equal(PhoneChangeConfirmation.NoPerson, await ConfirmAsync(person.AuthUserId, pendingChange));
    }

    [Fact]
    public async Task Refunding_gives_back_the_charged_attempt()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await StartAsync(person.AuthUserId, pendingChange);
        Assert.NotNull(await ChargeAsync(person.AuthUserId, pendingChange.Id));

        await database.InScopeAsync<IPhoneChangeFlowRepository, bool>(async store =>
        {
            await store.RefundAsync(pendingChange.Id, Cancellation);

            return true;
        });

        Assert.Equal(0, (await database.AuthFlowAsync(pendingChange.Id)).Attempts);
    }

    // The code is ours, so a row without its digest could never be redeemed.
    [Fact]
    public async Task The_constraint_refuses_a_phone_change_row_with_no_digest()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var dbUpdateException = await Assert.ThrowsAsync<DbUpdateException>(
            () => database.ExpiredAuthFlowAsync(person.PersonId, "phone_change", secretHash: null, continuationToken: null));

        var cause = Assert.IsType<PostgresException>(dbUpdateException.InnerException);
        Assert.Equal(("23514", "auth_flow_kind_credential_chk"), (cause.SqlState, cause.ConstraintName));
    }

    private static PendingContactChange PendingChange() =>
        new(Guid.NewGuid(), NewPhone, new string('a', 64), Attempts: 0, Expiry);

    private Task<bool> StartAsync(Guid authUserId, PendingContactChange pendingChange) =>
        database.InScopeAsync<IPhoneChangeFlowRepository, bool>(store => store.StartAsync(authUserId, pendingChange, Cancellation));

    private Task<PhoneChangeConfirmation> ConfirmAsync(Guid authUserId, PendingContactChange pendingChange) =>
        database.InScopeAsync<IPhoneChangeFlowRepository, PhoneChangeConfirmation>(
            store => store.ConfirmAsync(authUserId, pendingChange, Cancellation));

    private Task<PendingContactChange?> ChargeAsync(Guid authUserId, Guid flowId) =>
        database.InScopeAsync<IPhoneChangeFlowRepository, PendingContactChange?>(store => store.ChargeAsync(
            authUserId, flowId, Expiry.AddHours(-1), ContactChangePolicy.MaxAttempts, Cancellation));

    // Past the store, whose start would replace the person's open row; concurrent starts can leave both.
    private Task OpenSecondChangeAsync(Guid personId, PendingContactChange pendingChange) =>
        database.RunAsServiceRole(async services =>
        {
            var context = services.Context();
            context.AuthFlows.Add(new StoredFlow
            {
                Id = pendingChange.Id,
                Kind = "phone_change",
                PersonId = personId,
                Subject = pendingChange.NewValue,
                SecretHash = pendingChange.SecretHash,
                ExpiresAt = pendingChange.ExpiresAt.UtcDateTime,
            });
            await context.SaveChangesAsync(Cancellation);
        });

    private async Task<PersonContact> ContactAsync(Guid authUserId) =>
        (await database.InScopeAsync<IPersonContactLookup, PersonContact?>(
            people => people.FindContactAsync(authUserId, Cancellation)))!;
}

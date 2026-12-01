using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

using StoredFlow = FinoboPlatform.Infrastructure.Persistence.Entities.AuthFlow;

namespace FinoboPlatform.IntegrationTests.Auth;

/// <summary>The email-change flow store against Postgres.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class EmailChangeFlowRepositoryTests(PlatformDatabaseFixture database)
{
    private const string NewEmail = "ny@finobo.dk";

    // Far off, because every start sweeps expired rows and would take this suite's with it.
    private static readonly DateTimeOffset Expiry = new(2099, 9, 10, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Starting_a_change_writes_the_row_the_domain_handed_it()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();

        var started = await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));
        var stored = await database.AuthFlowAsync(pendingChange.Id);

        Assert.True(started);
        Assert.Equal(
            (pendingChange.NewValue, pendingChange.SecretHash, pendingChange.Attempts, pendingChange.ExpiresAt.UtcDateTime),
            (stored.Subject, stored.SecretHash, stored.Attempts, stored.ExpiresAt));
    }

    [Fact]
    public async Task Starting_a_change_lands_under_the_kind_the_constraint_allows()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();

        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));

        var row = await database.QueryAsServiceRole(services => services.Context().AuthFlows
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == pendingChange.Id, Cancellation));

        Assert.Equal("email_change_current", row.Kind);
        Assert.Equal(person.PersonId, row.PersonId);
        Assert.Equal(0, row.Attempts);
    }

    [Fact]
    public async Task Starting_a_second_change_replaces_the_one_that_was_open()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var first = PendingChange();
        var second = PendingChange();

        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, first, Cancellation));
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, second, Cancellation));

        Assert.False(await database.AuthFlowExistsAsync(first.Id));
        Assert.True(await database.AuthFlowExistsAsync(second.Id));
    }

    [Fact]
    public async Task Starting_a_second_change_replaces_one_that_had_proved_the_current_address()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var first = PendingChange();
        var second = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, first, Cancellation));
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.AdvanceAsync(first, Cancellation));

        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, second, Cancellation));

        Assert.False(await database.AuthFlowExistsAsync(first.Id));
        Assert.True(await database.AuthFlowExistsAsync(second.Id));
    }

    [Fact]
    public async Task Starting_a_change_leaves_another_persons_flow_where_it_was()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var theirChange = PendingChange();

        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(theirs.AuthUserId, theirChange, Cancellation));
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(mine.AuthUserId, PendingChange(), Cancellation));

        Assert.True(await database.AuthFlowExistsAsync(theirChange.Id));
    }

    [Fact]
    public async Task Starting_a_change_for_an_account_with_no_person_row_writes_nothing()
    {
        Assert.False(await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(Guid.NewGuid(), PendingChange(), Cancellation)));
    }

    [Fact]
    public async Task Charging_a_change_counts_one_attempt_per_call_and_answers_the_charged_flow()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));

        await ChargeAsync(person.AuthUserId, pendingChange.Id);
        var charged = await ChargeAsync(person.AuthUserId, pendingChange.Id);

        Assert.Equal(pendingChange with { Attempts = 2 }, charged);
        Assert.Equal(2, await AttemptsAsync(pendingChange.Id));
    }

    [Fact]
    public async Task Charging_a_change_at_the_cap_answers_nothing_and_charges_nothing()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange() with { Attempts = ContactChangePolicy.MaxAttempts };
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));

        Assert.Null(await ChargeAsync(person.AuthUserId, pendingChange.Id));
        Assert.Equal(ContactChangePolicy.MaxAttempts, await AttemptsAsync(pendingChange.Id));
    }

    [Fact]
    public async Task Charging_an_expired_change_answers_nothing_and_charges_nothing()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));

        Assert.Null(await ChargeAsync(person.AuthUserId, pendingChange.Id, now: Expiry));
        Assert.Equal(0, await AttemptsAsync(pendingChange.Id));
    }

    [Fact]
    public async Task Charging_another_accounts_change_answers_nothing_and_charges_nothing()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(theirs.AuthUserId, pendingChange, Cancellation));

        Assert.Null(await ChargeAsync(mine.AuthUserId, pendingChange.Id));
        Assert.Equal(0, await AttemptsAsync(pendingChange.Id));
    }

    [Theory]
    [InlineData(EmailChangeStage.NewAddress)]
    [InlineData(EmailChangeStage.CurrentAddress)]
    public async Task Charging_a_flow_at_the_other_stage_answers_nothing_and_charges_nothing(EmailChangeStage stage)
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));
        if (stage == EmailChangeStage.CurrentAddress)
        {
            await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.AdvanceAsync(pendingChange, Cancellation));
        }

        Assert.Null(await ChargeAsync(person.AuthUserId, pendingChange.Id, stage));
        Assert.Equal(0, await AttemptsAsync(pendingChange.Id));
    }

    [Fact]
    public async Task Advancing_moves_the_flow_once_onto_the_new_code_and_a_fresh_cap()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));
        await ChargeAsync(person.AuthUserId, pendingChange.Id);
        var newAddressChange = pendingChange with { SecretHash = new string('b', 64), ExpiresAt = Expiry.AddMinutes(-1) };

        var firstAdvanced = await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.AdvanceAsync(newAddressChange, Cancellation));
        var secondAdvanced = await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.AdvanceAsync(pendingChange, Cancellation));

        var stored = await database.AuthFlowAsync(pendingChange.Id);

        Assert.Equal((true, false), (firstAdvanced, secondAdvanced));
        Assert.Equal(
            ("email_change", newAddressChange.SecretHash, 0, newAddressChange.ExpiresAt.UtcDateTime),
            (stored.Kind, stored.SecretHash, stored.Attempts, stored.ExpiresAt));
    }

    [Fact]
    public async Task Starting_a_change_deletes_every_expired_flow_whoever_and_whatever_kind_it_is()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var expiredRegistration = await database.ExpiredAuthFlowAsync(theirs.PersonId, "sign_up", null, "a-handle");
        var expiredReset = await database.ExpiredAuthFlowAsync(theirs.PersonId, "password_reset", null, "a-handle");
        var open = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(theirs.AuthUserId, open, Cancellation));

        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(mine.AuthUserId, PendingChange(), Cancellation));

        Assert.False(await database.AuthFlowExistsAsync(expiredRegistration));
        Assert.False(await database.AuthFlowExistsAsync(expiredReset));
        Assert.True(await database.AuthFlowExistsAsync(open.Id));
    }

    [Fact]
    public async Task Refunding_gives_back_one_attempt_and_never_goes_below_zero()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));
        await ChargeAsync(person.AuthUserId, pendingChange.Id);

        await RefundAsync(pendingChange.Id, EmailChangeStage.CurrentAddress);
        await RefundAsync(pendingChange.Id, EmailChangeStage.CurrentAddress);

        Assert.Equal(0, await AttemptsAsync(pendingChange.Id));
    }

    [Fact]
    public async Task A_current_address_refund_landing_after_the_advance_gives_no_attempt_back()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));
        await ChargeAsync(person.AuthUserId, pendingChange.Id);
        await ChargeAsync(person.AuthUserId, pendingChange.Id);
        await RefundAsync(pendingChange.Id, EmailChangeStage.CurrentAddress);
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.AdvanceAsync(pendingChange, Cancellation));
        for (var attempt = 0; attempt < ContactChangePolicy.MaxAttempts; attempt++)
        {
            await ChargeAsync(person.AuthUserId, pendingChange.Id, EmailChangeStage.NewAddress);
        }

        await RefundAsync(pendingChange.Id, EmailChangeStage.CurrentAddress);

        Assert.Null(await ChargeAsync(person.AuthUserId, pendingChange.Id, EmailChangeStage.NewAddress));
    }

    [Fact]
    public async Task Consuming_a_flow_removes_it()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));

        await database.InScopeAsync<IEmailChangeFlowRepository>(store => store.ConsumeAsync(pendingChange.Id, Cancellation));

        Assert.False(await database.AuthFlowExistsAsync(pendingChange.Id));
    }

    [Fact]
    public async Task Consuming_a_flow_removes_every_other_change_of_its_person()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.AdvanceAsync(pendingChange, Cancellation));
        var otherFlowId = await OpenSecondChangeAsync(person.PersonId);

        await database.InScopeAsync<IEmailChangeFlowRepository>(store => store.ConsumeAsync(pendingChange.Id, Cancellation));

        Assert.False(await database.AuthFlowExistsAsync(pendingChange.Id));
        Assert.False(await database.AuthFlowExistsAsync(otherFlowId));
    }

    [Fact]
    public async Task Starting_and_consuming_a_change_leave_the_same_persons_reset_and_phone_change_alone()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var reset = new PendingPasswordReset(Guid.NewGuid(), person.PersonId, NewEmail, "a-handle", 0, Expiry);
        await database.InScopeAsync<IPasswordResetFlowRepository, bool>(store => store.StartAsync(reset, Cancellation));
        var phoneChange = PendingChange() with { NewValue = "+4522334455" };
        await database.InScopeAsync<IPhoneChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, phoneChange, Cancellation));
        var pendingChange = PendingChange();

        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));
        await database.InScopeAsync<IEmailChangeFlowRepository>(store => store.ConsumeAsync(pendingChange.Id, Cancellation));

        Assert.True(await database.AuthFlowExistsAsync(reset.Id));
        Assert.True(await database.AuthFlowExistsAsync(phoneChange.Id));
    }

    [Fact]
    public async Task The_expiry_comes_back_as_the_instant_it_went_in()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();

        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));

        Assert.Equal(Expiry, (await ChargeAsync(person.AuthUserId, pendingChange.Id))!.ExpiresAt);
    }

    // Denied, not filtered to no rows: the table has no `authenticated` grant.
    [Fact]
    public async Task A_caller_scope_is_refused_the_table_outright()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var pendingChange = PendingChange();
        await database.InScopeAsync<IEmailChangeFlowRepository, bool>(store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => database.QueryAsAuthenticated(
                person.AuthUserId,
                services => services.Context().AuthFlows.AsNoTracking().CountAsync(Cancellation),
                Cancellation));

        Assert.Equal("42501", refused.SqlState);
    }

    private static PendingContactChange PendingChange() =>
        new(Guid.NewGuid(), NewEmail, new string('a', 64), Attempts: 0, Expiry);

    // Past the store, whose start would delete the person's first row; concurrent starts can leave both.
    private Task<Guid> OpenSecondChangeAsync(Guid personId) =>
        database.QueryAsServiceRole(async services =>
        {
            var context = services.Context();
            var row = new StoredFlow
            {
                Id = Guid.NewGuid(),
                Kind = "email_change_current",
                PersonId = personId,
                Subject = NewEmail,
                SecretHash = new string('c', 64),
                ExpiresAt = Expiry.UtcDateTime,
            };
            context.AuthFlows.Add(row);
            await context.SaveChangesAsync(Cancellation);

            return row.Id;
        });

    private Task RefundAsync(Guid flowId, EmailChangeStage stage) =>
        database.InScopeAsync<IEmailChangeFlowRepository>(store => store.RefundAsync(flowId, stage, Cancellation));

    private async Task<int> AttemptsAsync(Guid flowId) => (await database.AuthFlowAsync(flowId)).Attempts;

    private Task<PendingContactChange?> ChargeAsync(
        Guid authUserId,
        Guid flowId,
        EmailChangeStage stage = EmailChangeStage.CurrentAddress,
        DateTimeOffset? now = null) =>
        database.InScopeAsync<IEmailChangeFlowRepository, PendingContactChange?>(store => store.ChargeAsync(
            authUserId,
            flowId,
            stage,
            now ?? Expiry.AddHours(-1),
            ContactChangePolicy.MaxAttempts,
            Cancellation));
}

using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

using StoredFlow = FinoboPlatform.Infrastructure.Persistence.Entities.AuthFlow;

namespace FinoboPlatform.IntegrationTests.Auth;

/// <summary>The password-reset flow store against Postgres.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PasswordResetFlowRepositoryTests(PlatformDatabaseFixture database)
{
    private const string Address = "kunde@finobo.dk";

    private const string Handle = "a-continuation-handle";

    // Far off, because every start sweeps expired rows and would take this suite's with it.
    private static readonly DateTimeOffset Expiry = new(2099, 9, 10, 19, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Starting_a_reset_writes_the_row_the_domain_handed_it()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person.PersonId);

        var started = await StoreAsync(store => store.StartAsync(flow, Cancellation));
        var stored = await database.AuthFlowAsync(flow.Id);

        Assert.True(started);
        Assert.Equal(
            (flow.PersonId, flow.Address, flow.ContinuationToken, flow.Attempts, flow.ExpiresAt.UtcDateTime),
            (stored.PersonId, stored.Subject, stored.ContinuationToken, stored.Attempts, stored.ExpiresAt));
    }

    [Fact]
    public async Task Starting_a_reset_lands_under_the_kind_the_constraint_allows()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person.PersonId);

        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        var row = await database.AuthFlowAsync(flow.Id);

        Assert.Equal("password_reset", row.Kind);
        Assert.Equal(person.PersonId, row.PersonId);
        Assert.Equal(Handle, row.ContinuationToken);
        Assert.Null(row.SecretHash);
    }

    // The reset's code is the provider's, so a row without the handle could never be redeemed.
    [Fact]
    public async Task A_reset_row_with_no_handle_is_refused_by_the_constraint()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var refused = await RefusalOfAsync(
            person.PersonId, "password_reset", secretHash: null, continuationToken: null);

        Assert.Equal("23514", refused.SqlState);
        Assert.Equal("auth_flow_kind_credential_chk", refused.ConstraintName);
    }

    [Fact]
    public async Task A_reset_row_carrying_a_digest_is_refused_by_the_same_constraint()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var refused = await RefusalOfAsync(
            person.PersonId, "password_reset", new string('a', 64), Handle);

        Assert.Equal("23514", refused.SqlState);
        Assert.Equal("auth_flow_kind_credential_chk", refused.ConstraintName);
    }

    // The constraint is rebuilt, and losing either half would pass every reset test.
    [Theory]
    [InlineData("sign_up", null, null)]
    [InlineData("email_change", null, Handle)]
    [InlineData("email_change_current", null, Handle)]
    public async Task The_other_kinds_keep_the_credential_the_constraint_gave_them(
        string kind,
        string? secretHash,
        string? continuationToken)
    {
        var person = await database.NewPersonAsync(Cancellation);

        var refused = await RefusalOfAsync(person.PersonId, kind, secretHash, continuationToken);

        Assert.Equal("auth_flow_kind_credential_chk", refused.ConstraintName);
    }

    [Fact]
    public async Task Starting_a_second_reset_replaces_the_one_that_was_open()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var first = Flow(person.PersonId);
        var second = Flow(person.PersonId);

        await StoreAsync(store => store.StartAsync(first, Cancellation));
        await StoreAsync(store => store.StartAsync(second, Cancellation));

        Assert.False(await database.AuthFlowExistsAsync(first.Id));
        Assert.True(await database.AuthFlowExistsAsync(second.Id));
    }

    [Fact]
    public async Task Starting_a_reset_leaves_the_same_persons_registration_alone()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var registration = new PendingSignUp(
            Guid.NewGuid(),
            SignUpFlowKind.SignUp,
            person.PersonId,
            person.Email!,
            Handle,
            0,
            Expiry);

        await SignUpStoreAsync(store => store.StartAsync(registration, Cancellation));
        await StoreAsync(store => store.StartAsync(Flow(person.PersonId), Cancellation));

        // One open flow per person per kind, so the replace is scoped by kind as well.
        Assert.NotNull(await SignUpStoreAsync(
            store => store.FindAsync(registration.Id, [SignUpFlowKind.SignUp], Cancellation)));
    }

    // Without the kind predicate a registration's id would write a password for its person.
    [Fact]
    public async Task Charging_a_reset_answers_nothing_for_a_registration_row_and_charges_nothing()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var registration = new PendingSignUp(
            Guid.NewGuid(),
            SignUpFlowKind.SignUp,
            person.PersonId,
            Address,
            Handle,
            0,
            Expiry);

        await SignUpStoreAsync(store => store.StartAsync(registration, Cancellation));

        Assert.Null(await ChargeAsync(registration.Id));
        Assert.Equal(0, (await database.AuthFlowAsync(registration.Id)).Attempts);
    }

    [Fact]
    public async Task Charging_a_reset_answers_nothing_for_an_email_change_row_and_charges_nothing()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var change = new PendingContactChange(Guid.NewGuid(), Address, new string('a', 64), 0, Expiry);

        await ChangeStoreAsync(store => store.StartAsync(person.AuthUserId, change, Cancellation));

        Assert.Null(await ChargeAsync(change.Id));
        Assert.Equal(0, (await database.AuthFlowAsync(change.Id)).Attempts);
    }

    [Fact]
    public async Task Starting_a_reset_for_a_person_that_is_not_there_writes_nothing()
    {
        Assert.False(await StoreAsync(store => store.StartAsync(Flow(Guid.NewGuid()), Cancellation)));
    }

    [Fact]
    public async Task Carrying_the_handle_forward_replaces_the_one_the_row_held()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person.PersonId);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        await RunAsync(store => store.CarryForwardAsync(flow.Id, "a-fresher-handle", Cancellation));

        Assert.Equal("a-fresher-handle", (await database.AuthFlowAsync(flow.Id)).ContinuationToken);
    }

    [Fact]
    public async Task Charging_a_reset_counts_one_attempt_per_call_and_answers_the_charged_flow()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person.PersonId);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        await ChargeAsync(flow.Id);
        var charged = await ChargeAsync(flow.Id);

        Assert.Equal(flow with { Attempts = 2 }, charged);
        Assert.Equal(2, (await database.AuthFlowAsync(flow.Id)).Attempts);
    }

    [Fact]
    public async Task Refunding_a_reset_gives_back_one_attempt_and_never_goes_below_zero()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person.PersonId);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));
        await ChargeAsync(flow.Id);

        await RunAsync(store => store.RefundAsync(flow.Id, Cancellation));
        await RunAsync(store => store.RefundAsync(flow.Id, Cancellation));

        Assert.Equal(0, (await database.AuthFlowAsync(flow.Id)).Attempts);
    }

    [Fact]
    public async Task Charging_a_reset_at_the_cap_answers_nothing_and_charges_nothing()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person.PersonId) with { Attempts = PasswordResetPolicy.MaxAttempts };
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        Assert.Null(await ChargeAsync(flow.Id));
        Assert.Equal(PasswordResetPolicy.MaxAttempts, (await database.AuthFlowAsync(flow.Id)).Attempts);
    }

    [Fact]
    public async Task Charging_an_expired_reset_answers_nothing_and_charges_nothing()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person.PersonId);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        Assert.Null(await ChargeAsync(flow.Id, now: Expiry));
        Assert.Equal(0, (await database.AuthFlowAsync(flow.Id)).Attempts);
    }

    [Fact]
    public async Task Starting_a_reset_deletes_every_expired_flow_whoever_and_whatever_kind_it_is()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var expiredRegistration = await database.ExpiredAuthFlowAsync(theirs.PersonId, "sign_up", null, Handle);
        var expiredChange = await database.ExpiredAuthFlowAsync(theirs.PersonId, "email_change", new string('a', 64), null);
        var open = Flow(theirs.PersonId);
        await StoreAsync(store => store.StartAsync(open, Cancellation));

        await StoreAsync(store => store.StartAsync(Flow(mine.PersonId), Cancellation));

        Assert.False(await database.AuthFlowExistsAsync(expiredRegistration));
        Assert.False(await database.AuthFlowExistsAsync(expiredChange));
        Assert.True(await database.AuthFlowExistsAsync(open.Id));
    }

    [Fact]
    public async Task Consuming_a_reset_removes_it()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person.PersonId);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        await RunAsync(store => store.ConsumeAsync(flow.Id, Cancellation));

        Assert.False(await database.AuthFlowExistsAsync(flow.Id));
    }

    [Fact]
    public async Task The_expiry_comes_back_as_the_instant_it_went_in()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person.PersonId);

        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        Assert.Equal(Expiry, (await ChargeAsync(flow.Id))!.ExpiresAt);
    }

    // A refusal, not an empty read: the table has no `authenticated` grant at all.
    [Fact]
    public async Task A_caller_scope_is_refused_the_table_outright()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await StoreAsync(store => store.StartAsync(Flow(person.PersonId), Cancellation));

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => database.QueryAsAuthenticated(
                person.AuthUserId,
                services => services.Context().AuthFlows.AsNoTracking().CountAsync(Cancellation),
                Cancellation));

        Assert.Equal("42501", refused.SqlState);
    }

    private static PendingPasswordReset Flow(Guid personId) =>
        new(Guid.NewGuid(), personId, Address, Handle, Attempts: 0, Expiry);

    /// <summary>The database's refusal, unwrapped from the update it aborted.</summary>
    private async Task<PostgresException> RefusalOfAsync(
        Guid personId,
        string kind,
        string? secretHash,
        string? continuationToken)
    {
        var refused = await Assert.ThrowsAsync<DbUpdateException>(
            () => WriteRawAsync(personId, kind, secretHash, continuationToken));

        return Assert.IsType<PostgresException>(refused.InnerException);
    }

    private Task<int> WriteRawAsync(Guid personId, string kind, string? secretHash, string? continuationToken) =>
        database.QueryAsServiceRole(async services =>
        {
            var context = services.Context();
            context.AuthFlows.Add(new StoredFlow
            {
                Id = Guid.NewGuid(),
                Kind = kind,
                PersonId = personId,
                Subject = Address,
                SecretHash = secretHash,
                ContinuationToken = continuationToken,
                ExpiresAt = Expiry.UtcDateTime,
            });

            return await context.SaveChangesAsync(Cancellation);
        });

    private async Task<T> StoreAsync<T>(Func<IPasswordResetFlowRepository, Task<T>> work)
    {
        await using var services = database.Scope();

        return await work(services.ServiceProvider.GetRequiredService<IPasswordResetFlowRepository>());
    }

    private async Task RunAsync(Func<IPasswordResetFlowRepository, Task> work)
    {
        await using var services = database.Scope();

        await work(services.ServiceProvider.GetRequiredService<IPasswordResetFlowRepository>());
    }

    private async Task<T> SignUpStoreAsync<T>(Func<ISignUpFlowRepository, Task<T>> work)
    {
        await using var services = database.Scope();

        return await work(services.ServiceProvider.GetRequiredService<ISignUpFlowRepository>());
    }

    private async Task<T> ChangeStoreAsync<T>(Func<IEmailChangeFlowRepository, Task<T>> work)
    {
        await using var services = database.Scope();

        return await work(services.ServiceProvider.GetRequiredService<IEmailChangeFlowRepository>());
    }

    private Task<PendingPasswordReset?> ChargeAsync(Guid flowId, DateTimeOffset? now = null) =>
        StoreAsync(store => store.ChargeAsync(
            flowId,
            now ?? Expiry.AddHours(-1),
            PasswordResetPolicy.MaxAttempts,
            Cancellation));
}

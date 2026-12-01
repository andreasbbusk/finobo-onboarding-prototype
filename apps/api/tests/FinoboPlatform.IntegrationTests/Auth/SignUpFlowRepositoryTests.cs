using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

using StoredFlow = FinoboPlatform.Infrastructure.Persistence.Entities.AuthFlow;

namespace FinoboPlatform.IntegrationTests.Auth;

/// <summary>The registration flow store against Postgres.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class SignUpFlowRepositoryTests(PlatformDatabaseFixture database)
{
    private const string Address = "ny.kunde@finobo.dk";

    private const string Handle = "a-continuation-handle";

    // Far off, because every start sweeps expired rows and would take this suite's with it.
    private static readonly DateTimeOffset Expiry = new(2099, 9, 10, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Starting_a_registration_writes_the_row_the_domain_handed_it()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);

        var started = await StoreAsync(store => store.StartAsync(flow, Cancellation));

        Assert.True(started);
        Assert.Equal(flow, await FindAsync(flow.Id));
    }

    // The flow stores no copy of the name, so the confirm reads the one the person row holds.
    [Fact]
    public async Task Finding_a_registration_reads_the_name_off_the_persons_row()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        await NameAsync(person.PersonId, "Ada", "Lovelace");

        Assert.Equal(new AccountName("Ada", "Lovelace"), (await FindAsync(flow.Id))?.Name);
    }

    [Fact]
    public async Task Finding_a_registration_whose_person_lacks_a_surname_reads_no_name()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        await NameAsync(person.PersonId, "Ada", lastName: null);

        var found = await FindAsync(flow.Id);

        Assert.NotNull(found);
        Assert.Null(found.Name);
    }

    [Fact]
    public async Task Starting_a_registration_lands_under_the_kind_the_constraint_allows()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);

        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        var row = await RowAsync(flow.Id);

        Assert.Equal("sign_up", row.Kind);
        Assert.Equal(person.PersonId, row.PersonId);
        Assert.Equal(Handle, row.ContinuationToken);
        Assert.Equal(0, row.Attempts);
    }

    [Fact]
    public async Task Starting_the_funnels_registration_lands_under_its_own_kind()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person, SignUpFlowKind.OnboardingSignUp);

        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        Assert.Equal("onboarding_sign_up", (await RowAsync(flow.Id)).Kind);
    }

    // Without the kind predicate the funnel's flow would finish at the plain confirm, leaving onboarding open.
    [Fact]
    public async Task Finding_a_plain_registration_answers_nothing_for_the_funnels_row()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var funnel = Flow(person, SignUpFlowKind.OnboardingSignUp);

        await StoreAsync(store => store.StartAsync(funnel, Cancellation));

        Assert.Null(await FindAsync(funnel.Id, SignUpFlowKind.SignUp));
        Assert.NotNull(await FindAsync(funnel.Id, SignUpFlowKind.OnboardingSignUp));
    }

    [Fact]
    public async Task Finding_the_funnels_registration_answers_nothing_for_a_plain_row()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var plain = Flow(person);

        await StoreAsync(store => store.StartAsync(plain, Cancellation));

        Assert.Null(await FindAsync(plain.Id, SignUpFlowKind.OnboardingSignUp));
        Assert.NotNull(await FindAsync(plain.Id, SignUpFlowKind.SignUp));
    }

    [Fact]
    public async Task A_lookup_naming_both_kinds_answers_either_row()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var plain = Flow(mine);
        var funnel = Flow(theirs, SignUpFlowKind.OnboardingSignUp);

        await StoreAsync(store => store.StartAsync(plain, Cancellation));
        await StoreAsync(store => store.StartAsync(funnel, Cancellation));

        Assert.Equal(
            SignUpFlowKind.SignUp,
            (await FindAsync(plain.Id, SignUpFlowKind.SignUp, SignUpFlowKind.OnboardingSignUp))?.Kind);
        Assert.Equal(
            SignUpFlowKind.OnboardingSignUp,
            (await FindAsync(funnel.Id, SignUpFlowKind.SignUp, SignUpFlowKind.OnboardingSignUp))?.Kind);
    }

    [Fact]
    public async Task The_funnels_row_with_no_handle_is_refused_by_the_constraint()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var refused = await RefusalOfAsync(
            person.PersonId,
            "onboarding_sign_up",
            secretHash: null,
            continuationToken: null);

        Assert.Equal("23514", refused.SqlState);
        Assert.Equal("auth_flow_kind_credential_chk", refused.ConstraintName);
    }

    [Fact]
    public async Task Starting_the_funnels_registration_leaves_the_same_persons_plain_one_alone()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var plain = Flow(person);

        await StoreAsync(store => store.StartAsync(plain, Cancellation));
        await StoreAsync(store => store.StartAsync(
            Flow(person, SignUpFlowKind.OnboardingSignUp),
            Cancellation));

        // One open flow per person per kind, so the replace is scoped by kind as well.
        Assert.NotNull(await FindAsync(plain.Id));
    }

    // The code is the tenant's, so nothing of ours is digested; the constraint keeps that from weakening email change.
    [Fact]
    public async Task A_registration_row_carries_no_secret_digest()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);

        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        Assert.Null((await RowAsync(flow.Id)).SecretHash);
    }

    [Fact]
    public async Task A_registration_row_with_no_handle_is_refused_by_the_constraint()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var refused = await RefusalOfAsync(person.PersonId, "sign_up", secretHash: null, continuationToken: null);

        Assert.Equal("23514", refused.SqlState);
        Assert.Equal("auth_flow_kind_credential_chk", refused.ConstraintName);
    }

    [Fact]
    public async Task An_email_change_row_with_no_digest_is_refused_by_the_same_constraint()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var refused = await RefusalOfAsync(person.PersonId, "email_change", secretHash: null, continuationToken: Handle);

        Assert.Equal("23514", refused.SqlState);
        Assert.Equal("auth_flow_kind_credential_chk", refused.ConstraintName);
    }

    [Fact]
    public async Task A_kind_the_constraint_does_not_carry_is_refused()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var refused = await RefusalOfAsync(person.PersonId, "magic_link", secretHash: null, continuationToken: Handle);

        Assert.Equal("23514", refused.SqlState);
        Assert.Equal("auth_flow_kind_credential_chk", refused.ConstraintName);
    }

    // This store never writes it, so the check is measured over the whole set it closes.
    [Fact]
    public async Task The_reset_kind_is_admitted_by_the_same_check()
    {
        var person = await database.NewPersonAsync(Cancellation);

        await WriteRawAsync(person.PersonId, "password_reset", secretHash: null, continuationToken: Handle);
    }

    [Fact]
    public async Task Starting_a_second_registration_replaces_the_one_that_was_open()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var first = Flow(person);
        var second = Flow(person);

        await StoreAsync(store => store.StartAsync(first, Cancellation));
        await StoreAsync(store => store.StartAsync(second, Cancellation));

        Assert.Null(await FindAsync(first.Id));
        Assert.NotNull(await FindAsync(second.Id));
    }

    [Fact]
    public async Task Starting_with_a_last_name_writes_it_on_the_person_with_the_flow()
    {
        var personId = await database.NewUnlinkedPersonAsync(Cancellation);
        var signUp = await FlowForPersonAsync(personId);

        Assert.True(await StoreAsync(store => store.StartWithLastNameAsync(signUp, "Holm", Cancellation)));

        Assert.NotNull(await FindAsync(signUp.Id));
        Assert.Equal("Holm", await LastNameAsync(personId));
    }

    [Fact]
    public async Task A_second_start_with_a_last_name_replaces_both_the_flow_and_the_name()
    {
        var personId = await database.NewUnlinkedPersonAsync(Cancellation);
        var first = await FlowForPersonAsync(personId);
        var second = await FlowForPersonAsync(personId);

        await StoreAsync(store => store.StartWithLastNameAsync(first, "Holm", Cancellation));
        await StoreAsync(store => store.StartWithLastNameAsync(second, "Holmm", Cancellation));

        Assert.Null(await FindAsync(first.Id));
        Assert.NotNull(await FindAsync(second.Id));
        Assert.Equal("Holmm", await LastNameAsync(personId));
    }

    [Fact]
    public async Task Starting_with_a_last_name_never_renames_a_person_who_has_a_login()
    {
        var person = await database.NewPersonAsync(Cancellation);

        await StoreAsync(store => store.StartWithLastNameAsync(Flow(person.PersonId), "Holm", Cancellation));

        Assert.Null(await LastNameAsync(person.PersonId));
    }

    [Fact]
    public async Task Starting_a_registration_leaves_another_persons_flow_where_it_was()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var ours = Flow(theirs);

        await StoreAsync(store => store.StartAsync(ours, Cancellation));
        await StoreAsync(store => store.StartAsync(Flow(mine), Cancellation));

        Assert.NotNull(await FindAsync(ours.Id));
    }

    [Fact]
    public async Task Starting_a_registration_leaves_the_same_persons_email_change_alone()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var change = new PendingContactChange(Guid.NewGuid(), Address, new string('a', 64), 0, Expiry);

        await ChangeStoreAsync(store => store.StartAsync(person.AuthUserId, change, Cancellation));
        await StoreAsync(store => store.StartAsync(Flow(person), Cancellation));

        // One open flow per person per kind, so the replace is scoped by kind as well.
        Assert.True(await database.AuthFlowExistsAsync(change.Id));
    }

    [Fact]
    public async Task Starting_a_registration_for_a_person_that_is_not_there_writes_nothing()
    {
        Assert.False(await StoreAsync(store => store.StartAsync(Flow(Guid.NewGuid()), Cancellation)));
    }

    [Fact]
    public async Task Finding_a_registration_answers_nothing_for_an_email_change_row()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var change = new PendingContactChange(Guid.NewGuid(), Address, new string('a', 64), 0, Expiry);

        await ChangeStoreAsync(store => store.StartAsync(person.AuthUserId, change, Cancellation));

        Assert.Null(await FindAsync(change.Id));
    }

    [Fact]
    public async Task Carrying_the_handle_forward_replaces_the_one_the_row_held()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        await RunAsync(store => store.CarryForwardAsync(flow.Id, "a-fresher-handle", Cancellation));

        Assert.Equal("a-fresher-handle", (await FindAsync(flow.Id))!.ContinuationToken);
    }

    [Fact]
    public async Task Charging_a_registration_counts_one_attempt_per_call_and_answers_the_charged_flow()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        await ChargeAsync(flow.Id, SignUpFlowKind.SignUp);
        var charged = await ChargeAsync(flow.Id, SignUpFlowKind.SignUp);

        Assert.Equal(flow with { Attempts = 2 }, charged);
        Assert.Equal(2, (await FindAsync(flow.Id))!.Attempts);
    }

    [Fact]
    public async Task Refunding_a_registration_gives_back_one_attempt_and_never_goes_below_zero()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));
        await ChargeAsync(flow.Id, SignUpFlowKind.SignUp);

        await RunAsync(store => store.RefundAsync(flow.Id, Cancellation));
        await RunAsync(store => store.RefundAsync(flow.Id, Cancellation));

        Assert.Equal(0, (await FindAsync(flow.Id))!.Attempts);
    }

    [Fact]
    public async Task Charging_a_registration_at_the_cap_answers_nothing_and_charges_nothing()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person) with { Attempts = SignUpPolicy.MaxAttempts };
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        Assert.Null(await ChargeAsync(flow.Id, SignUpFlowKind.SignUp));
        Assert.Equal(SignUpPolicy.MaxAttempts, (await FindAsync(flow.Id))!.Attempts);
    }

    [Fact]
    public async Task A_registration_whose_person_was_readdressed_is_neither_found_nor_charged()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        await database.StampContactAsync(person.PersonId, $"{Guid.NewGuid():N}@example.com", null, Cancellation);

        Assert.Null(await FindAsync(flow.Id));
        Assert.Null(await ChargeAsync(flow.Id, SignUpFlowKind.SignUp));
        Assert.Equal(0, (await RowAsync(flow.Id)).Attempts);
    }

    [Fact]
    public async Task A_registration_matches_its_persons_address_whatever_the_case()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person) with { Address = person.Email!.ToUpperInvariant() };
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        Assert.NotNull(await FindAsync(flow.Id));
    }

    [Fact]
    public async Task Charging_an_expired_registration_answers_nothing_and_charges_nothing()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        Assert.Null(await ChargeAsync(flow.Id, SignUpFlowKind.SignUp, now: Expiry));
        Assert.Equal(0, (await FindAsync(flow.Id))!.Attempts);
    }

    [Fact]
    public async Task Charging_a_registration_of_another_kind_answers_nothing_and_charges_nothing()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var funnel = Flow(person, SignUpFlowKind.OnboardingSignUp);
        await StoreAsync(store => store.StartAsync(funnel, Cancellation));

        Assert.Null(await ChargeAsync(funnel.Id, SignUpFlowKind.SignUp));
        Assert.Equal(0, (await FindAsync(funnel.Id, SignUpFlowKind.OnboardingSignUp))!.Attempts);
    }

    [Fact]
    public async Task Starting_a_registration_deletes_every_expired_flow_whoever_and_whatever_kind_it_is()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var expiredReset = await database.ExpiredAuthFlowAsync(theirs.PersonId, "password_reset", null, Handle);
        var expiredChange = await database.ExpiredAuthFlowAsync(theirs.PersonId, "email_change", new string('a', 64), null);
        var open = Flow(theirs);
        await StoreAsync(store => store.StartAsync(open, Cancellation));

        await StoreAsync(store => store.StartAsync(Flow(mine), Cancellation));

        Assert.False(await database.AuthFlowExistsAsync(expiredReset));
        Assert.False(await database.AuthFlowExistsAsync(expiredChange));
        Assert.NotNull(await FindAsync(open.Id));
    }

    [Fact]
    public async Task Consuming_a_registration_removes_it()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);
        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        await RunAsync(store => store.ConsumeAsync(flow.Id, Cancellation));

        Assert.Null(await FindAsync(flow.Id));
    }

    [Fact]
    public async Task The_expiry_comes_back_as_the_instant_it_went_in()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = Flow(person);

        await StoreAsync(store => store.StartAsync(flow, Cancellation));

        Assert.Equal(Expiry, (await FindAsync(flow.Id))!.ExpiresAt);
    }

    // A refusal, not an empty read: the table has no `authenticated` grant at all.
    [Fact]
    public async Task A_caller_scope_is_refused_the_table_outright()
    {
        var person = await database.NewPersonAsync(Cancellation);
        await StoreAsync(store => store.StartAsync(Flow(person), Cancellation));

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => database.QueryAsAuthenticated(
                person.AuthUserId,
                services => services.Context().AuthFlows.AsNoTracking().CountAsync(Cancellation),
                Cancellation));

        Assert.Equal("42501", refused.SqlState);
    }

    // Revoking the grant is the only way to get a real 42501, whose detail names the failing row.
    [Fact]
    public async Task A_database_failure_is_sanitized()
    {
        var failure = await database.WithoutSelectAsync(
            "platform.auth_flow",
            "service_role",
            () => Assert.ThrowsAsync<InternalErrorException>(() => FindAsync(Guid.NewGuid())));

        Assert.Equal(AuthModuleMessages.SignUpStoreFailed, failure.Message);
        Assert.Equal("42501", Assert.IsType<PostgresException>(failure.InnerException).SqlState);
    }

    private static PendingSignUp Flow(Guid personId, SignUpFlowKind kind = SignUpFlowKind.SignUp) =>
        new(Guid.NewGuid(), kind, personId, Address, Handle, Attempts: 0, Expiry);

    /// <summary>A flow mailed to the address the person holds, which is the only flow the store reads back.</summary>
    private static PendingSignUp Flow(PlatformPerson person, SignUpFlowKind kind = SignUpFlowKind.SignUp) =>
        Flow(person.PersonId, kind) with { Address = person.Email! };

    /// <summary>A flow mailed to the address stored on the person row, which is the only flow the store reads back.</summary>
    private async Task<PendingSignUp> FlowForPersonAsync(Guid personId) =>
        Flow(personId) with { Address = await EmailAsync(personId) };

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

    /// <summary>One row written past the store, so the table's own constraints are the subject.</summary>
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

    /// <summary>Stamps both name columns on the person row, which no store here writes.</summary>
    private Task<int> NameAsync(Guid personId, string firstName, string? lastName) =>
        database.QueryAsServiceRole(services => services.Context().Database.ExecuteSqlAsync(
            $"update platform.person set first_name = {firstName}, last_name = {lastName} where id = {personId}",
            Cancellation));

    private async Task<string> EmailAsync(Guid personId)
    {
        var email = await database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.Email)
            .SingleAsync(Cancellation));

        // NewUnlinkedPersonAsync always stores an address. The store will not read a flow mailed elsewhere.
        return email ?? throw new InvalidOperationException("The person row has no email.");
    }

    private Task<string?> LastNameAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.LastName)
            .SingleAsync(Cancellation));

    private Task<StoredFlow> RowAsync(Guid flowId) =>
        database.QueryAsServiceRole(services => services.Context().AuthFlows
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == flowId, Cancellation));

    private async Task<T> StoreAsync<T>(Func<ISignUpFlowRepository, Task<T>> work)
    {
        await using var services = database.Scope();

        return await work(services.ServiceProvider.GetRequiredService<ISignUpFlowRepository>());
    }

    private async Task RunAsync(Func<ISignUpFlowRepository, Task> work)
    {
        await using var services = database.Scope();

        await work(services.ServiceProvider.GetRequiredService<ISignUpFlowRepository>());
    }

    private async Task<T> ChangeStoreAsync<T>(Func<IEmailChangeFlowRepository, Task<T>> work)
    {
        await using var services = database.Scope();

        return await work(services.ServiceProvider.GetRequiredService<IEmailChangeFlowRepository>());
    }

    private Task<PendingSignUp?> FindAsync(Guid flowId, params SignUpFlowKind[] kinds) =>
        StoreAsync(store => store.FindAsync(
            flowId,
            kinds.Length > 0 ? kinds : [SignUpFlowKind.SignUp],
            Cancellation));

    private Task<PendingSignUp?> ChargeAsync(Guid flowId, SignUpFlowKind kind, DateTimeOffset? now = null) =>
        StoreAsync(store => store.ChargeAsync(
            flowId,
            [kind],
            now ?? Expiry.AddHours(-1),
            SignUpPolicy.MaxAttempts,
            Cancellation));
}

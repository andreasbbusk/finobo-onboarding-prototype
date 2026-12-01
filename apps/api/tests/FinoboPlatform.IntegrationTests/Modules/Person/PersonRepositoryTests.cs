using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Core.Modules.Person.Interfaces;
using FinoboPlatform.Core.Primitives;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.People;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Person;

/// <summary>
/// The person module against real Postgres: its scope, the column-level grant, and the one RPC that
/// runs as the caller. A backend scope would read the same rows, so the wrong scope shows only in
/// the column grant and in <c>append_consent_event</c>'s claims check.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PersonRepositoryTests(PlatformDatabaseFixture database)
{
    private const string PreferenceCenter = "preference_center";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_unit_of_work_runs_as_the_caller_rather_than_as_the_backend()
    {
        var caller = await database.NewPersonAsync(Cancellation);
        await database.NewPersonAsync(Cancellation);

        var visibleToTheCaller = await ThroughTheUnitOfWork(
            caller.AuthUserId,
            db => db.People.CountAsync(Cancellation));
        var visibleToTheBackend = await database.QueryAsServiceRole(
            services => services.Context().People.CountAsync(Cancellation));

        Assert.Equal(1, visibleToTheCaller);
        Assert.True(visibleToTheBackend > 1, "the harness has to hold more than one person row for this to mean anything");
    }

    [Fact]
    public async Task Reading_the_profile_answers_the_callers_own_row()
    {
        var caller = await database.NewPersonAsync(Cancellation);

        var profile = await Repository(repository => repository.FindAsync(caller.AuthUserId, Cancellation));

        Assert.NotNull(profile);
        Assert.Equal(caller.PersonId, profile.Id);
    }

    [Fact]
    public async Task A_patch_writes_the_fields_it_carries_and_leaves_the_rest_alone()
    {
        var caller = await database.NewPersonAsync(Cancellation);
        await Update(caller.AuthUserId, new PersonPatch
        {
            FirstName = new PatchValue<string?>(true, "Åse"),
            City = new PatchValue<string?>(true, "København"),
        });

        var updated = await Update(caller.AuthUserId, new PersonPatch
        {
            City = new PatchValue<string?>(true, null),
        });

        Assert.NotNull(updated);
        Assert.Equal("Åse", updated.FirstName);
        Assert.Null(updated.City);
        Assert.Equal("Åse", (await ReadAsBackend(caller.PersonId)).FirstName);
    }

    [Fact]
    public async Task A_column_outside_the_update_grant_is_refused_as_a_403()
    {
        var caller = await database.NewPersonAsync(Cancellation);

        var granted = await ThroughTheWritePath(
            caller.AuthUserId,
            db => Row(db, caller.PersonId)
                .ExecuteUpdateAsync(set => set.SetProperty(person => person.City, "Aarhus"), Cancellation));

        var refusal = await Assert.ThrowsAsync<ForbiddenException>(() => ThroughTheWritePath(
            caller.AuthUserId,
            db => Row(db, caller.PersonId)
                .ExecuteUpdateAsync(set => set.SetProperty(person => person.Email, "grant@example.com"), Cancellation)));

        Assert.Equal(1, granted);
        Assert.Equal(403, refusal.Status);
        Assert.Equal(ApiErrorCode.Forbidden, refusal.Code);
        Assert.Equal("Aarhus", (await ReadAsBackend(caller.PersonId)).City);
    }

    [Fact]
    public async Task A_refused_profile_read_is_a_500_not_a_403()
    {
        var caller = await database.NewPersonAsync(Cancellation);

        var failure = await database.WithoutSelectAsync(
            "platform.person",
            "authenticated",
            () => Assert.ThrowsAsync<InternalErrorException>(
                () => Repository(repository => repository.FindAsync(caller.AuthUserId, Cancellation))));

        Assert.Equal(PersonMessages.ReadFailed, failure.Message);
        Assert.Equal("42501", Assert.IsType<PostgresException>(failure.InnerException).SqlState);
    }

    [Fact]
    public async Task A_refused_consents_read_is_a_500_not_a_403()
    {
        var caller = await database.NewPersonAsync(Cancellation);

        var failure = await database.WithoutSelectAsync(
            "platform.person",
            "authenticated",
            () => Assert.ThrowsAsync<InternalErrorException>(
                () => Repository(repository => repository.ListConsentsAsync(caller.AuthUserId, Cancellation))));

        Assert.Equal(PersonMessages.ReadFailed, failure.Message);
        Assert.Equal("42501", Assert.IsType<PostgresException>(failure.InnerException).SqlState);
    }

    [Fact]
    public async Task A_read_the_database_refuses_is_not_translated_into_a_403()
    {
        var caller = await database.NewPersonAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => ThroughTheUnitOfWork(
            caller.AuthUserId,
            db => db.ServiceTokens.CountAsync(Cancellation)));

        Assert.Equal("42501", refusal.SqlState);
        Assert.Equal("permission denied for table service_token", refusal.MessageText);
    }

    [Fact]
    public async Task An_unexpected_write_failure_is_a_sanitized_500()
    {
        var caller = await database.NewPersonAsync(Cancellation);

        var failure = await Assert.ThrowsAsync<InternalErrorException>(() => ThroughTheWritePath(
            caller.AuthUserId,
            db => db.Database.ExecuteSqlRawAsync(
                "select * from platform.missing_person_write_fence",
                Cancellation)));

        Assert.Equal(PersonMessages.WriteFailed, failure.Message);
        Assert.Equal("42P01", Assert.IsType<PostgresException>(failure.InnerException).SqlState);
    }

    [Fact]
    public async Task The_refusal_the_module_translates_is_the_column_grants_own_42501()
    {
        var caller = await database.NewPersonAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsAuthenticated(
            caller.AuthUserId,
            services => Row(services.Context(), caller.PersonId)
                .ExecuteUpdateAsync(set => set.SetProperty(person => person.Email, "grant@example.com"), Cancellation),
            Cancellation));

        Assert.Equal("42501", refusal.SqlState);
        Assert.Equal("permission denied for table person", refusal.MessageText);
    }

    [Fact]
    public async Task Appending_a_consent_records_it_for_the_caller()
    {
        var caller = await database.NewPersonAsync(Cancellation);

        var decision = await Repository(repository => repository.AppendConsentAsync(
            caller.AuthUserId, ConsentType.OneToOne, granted: true, PreferenceCenter, Cancellation));
        var stored = await database.QueryAsServiceRole(services => services.Context().ConsentEvents
            .AsNoTracking()
            .SingleAsync(row => row.PersonId == caller.PersonId, Cancellation));

        Assert.Equal(new ConsentDecision(ConsentType.OneToOne, true), decision);
        Assert.Equal("one_to_one", stored.ConsentType);
        Assert.Equal(PreferenceCenter, stored.Source);
    }

    [Fact]
    public async Task An_unexpected_consent_write_failure_is_a_sanitized_500()
    {
        var caller = await database.NewPersonAsync(Cancellation);

        var failure = await Assert.ThrowsAsync<InternalErrorException>(() => Repository(repository =>
            repository.AppendConsentAsync(
                caller.AuthUserId,
                ConsentType.OneToOne,
                granted: true,
                "unsupported_source",
                Cancellation)));

        Assert.Equal(PersonMessages.WriteFailed, failure.Message);
        Assert.Equal("23514", Assert.IsType<PostgresException>(failure.InnerException).SqlState);
    }

    [Fact]
    public async Task The_same_rpc_in_a_backend_scope_is_refused_for_having_no_caller()
    {
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsServiceRole(
            services => services.GetRequiredService<ConsentRpc>()
                .AppendConsentEvent("one_to_one", granted: true, PreferenceCenter, Cancellation)));

        Assert.Equal("28000", refusal.SqlState);
    }

    [Fact]
    public async Task Listing_consents_answers_the_decisions_the_caller_recorded()
    {
        var caller = await database.NewPersonAsync(Cancellation);
        await Repository(repository => repository.AppendConsentAsync(
            caller.AuthUserId, ConsentType.MarketingInformation, granted: true, PreferenceCenter, Cancellation));
        await Repository(repository => repository.AppendConsentAsync(
            caller.AuthUserId, ConsentType.MarketingInformation, granted: false, PreferenceCenter, Cancellation));

        var recorded = await Repository(repository =>
            repository.ListConsentsAsync(caller.AuthUserId, Cancellation));

        // The consent view is distinct-on per type, so the withdrawal replaces the
        // grant rather than joining it — the log accumulates, the state does not.
        Assert.Equal([new ConsentDecision(ConsentType.MarketingInformation, false)], recorded);
    }

    [Fact]
    public async Task Every_read_answers_a_caller_with_no_person_row_with_nothing()
    {
        var stranger = Guid.NewGuid();

        Assert.Null(await Repository(repository => repository.FindAsync(stranger, Cancellation)));
        Assert.Null(await Repository(repository => repository.ListConsentsAsync(stranger, Cancellation)));
        Assert.Null(await Repository(repository => repository.UpdateAsync(
            stranger, new PersonPatch { City = new PatchValue<string?>(true, "Aarhus") }, Cancellation)));
        Assert.Null(await Repository(repository => repository.AppendConsentAsync(
            stranger, ConsentType.OneToOne, granted: true, PreferenceCenter, Cancellation)));
    }

    private static IQueryable<Infrastructure.Persistence.Entities.Person> Row(
        PlatformDbContext database,
        Guid personId) =>
        database.People.Where(person => person.Id == personId);

    private Task<PersonProfile?> Update(Guid authUserId, PersonPatch patch) =>
        Repository(repository => repository.UpdateAsync(authUserId, patch, Cancellation));

    private async Task<Infrastructure.Persistence.Entities.Person> ReadAsBackend(Guid personId) =>
        await database.QueryAsServiceRole(services =>
            Row(services.Context(), personId).AsNoTracking().SingleAsync(Cancellation));

    /// <summary>
    /// A bare container scope, because each repository method opens its own <c>PlatformScope</c> and a
    /// second transaction on one context is refused.
    /// </summary>
    private async Task<T> Repository<T>(Func<IPersonRepository, Task<T>> work)
    {
        await using var services = database.Scope();

        return await work(services.ServiceProvider.GetRequiredService<IPersonRepository>());
    }

    /// <inheritdoc cref="PlatformScopeFactoryExtensions.RunAsUserAsync{T}(PlatformScopeFactory,Guid,Func{PlatformDbContext,Task{T}},CancellationToken)"/>
    private async Task<T> ThroughTheUnitOfWork<T>(Guid authUserId, Func<PlatformDbContext, Task<T>> work)
    {
        await using var services = database.Scope();

        return await services.ServiceProvider
            .GetRequiredService<PlatformScopeFactory>()
            .RunAsUserAsync(authUserId, work, Cancellation);
    }

    /// <inheritdoc cref="PersonRepository.WritingAsUserAsync"/>
    private Task<T> ThroughTheWritePath<T>(Guid authUserId, Func<PlatformDbContext, Task<T>> work) =>
        Repository(repository =>
            ((PersonRepository)repository).WritingAsUserAsync(authUserId, work, Cancellation));
}

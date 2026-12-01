using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Infrastructure.Persistence.Households;
using FinoboPlatform.Infrastructure.Persistence.People;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Person = FinoboPlatform.Infrastructure.Persistence.Entities.Person;

namespace FinoboPlatform.Infrastructure.Persistence.Onboarding;

// Every refusal is caught outside the scope: a raised exception aborts its transaction,
// so the scope has to be disposed — and therefore rolled back — before anything decides
// what the failure means.

/// <summary>The five onboarding writes, each in its own <c>service_role</c> scope. See <c>docs/api/modules/onboarding.md</c>.</summary>
internal sealed partial class OnboardingRepository(
    PlatformScopeFactory scopes,
    OnboardingRpc onboarding,
    TimeProvider clock,
    ILogger<OnboardingRepository> logger) : IOnboardingRepository
{
    /// <summary>What <c>save_contact_with_consents</c> raises for a person id that names nothing.</summary>
    private const string NoPersonRow = "P0002";

    /// <summary><c>now()</c>, not this process's clock, so the stamps compare with the row's other timestamps.</summary>
    private const string StampCompletion =
        """
        update platform.person
           set phone_confirmed_at = now(),
               onboarding_completed_at = now()
         where id = @person_id
        """;

    /// <summary>The step names the failure log line carries.</summary>
    private const string PersonStep = "person";
    private const string PropertyStep = "property";
    private const string GoalsStep = "goals";
    private const string LoansStep = "loans";
    private const string ContactStep = "contact and consents";
    private const string CompletionStep = "registration completion";
    private const string UnclaimedCasesStep = "unclaimed case purge";

    /// <inheritdoc/>
    public Task<ExistingPerson?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        FindOneAsync(people => people.Where(PersonEmailMatch.SameAs(email)), cancellationToken);

    /// <inheritdoc/>
    public Task<ExistingPerson?> FindAsync(Guid personId, CancellationToken cancellationToken) =>
        FindOneAsync(people => people.Where(person => person.Id == personId), cancellationToken);

    /// <exception cref="InternalErrorException">The lookup failed in the database.</exception>
    private async Task<ExistingPerson?> FindOneAsync(
        Func<IQueryable<Person>, IQueryable<Person>> match,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        try
        {
            return await scopes.RunAsBackendAsync(
                    database => ExistingPeople(database, match(database.People.AsNoTracking()), now)
                        .SingleOrDefaultAsync(cancellationToken),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(PersonStep, failure, OnboardingMessages.PersonResolveFailed);
        }
    }

    private static IQueryable<ExistingPerson> ExistingPeople(
        PlatformDbContext database,
        IQueryable<Person> people,
        DateTime now)
    {
        var liveInvitedPersonIds = database.HouseholdInvites
            .Where(HouseholdLiveInvite.IsLive(now))
            .Select(invite => invite.InvitedPersonId);

        return people.Select(person => new ExistingPerson(
            person.Id,
            person.Phone,
            person.AuthUserId != null,
            liveInvitedPersonIds.Contains(person.Id),
            database.HouseholdInvites.Any(invite => invite.InvitedPersonId == person.Id),
            person.HouseholdId != null
                && database.People.Any(other => other.HouseholdId == person.HouseholdId
                    && other.Id != person.Id
                    && other.AuthUserId != null),
            person.OnboardingCompletedAt != null));
    }

    /// <inheritdoc/>
    public async Task DeleteAbandonedAsync(Guid personId, string verifiedPhone, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        try
        {
            await scopes.RunAsBackendAsync(
                database => RemoveAbandonedAsync(database, personId, verifiedPhone, now, cancellationToken),
                cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed("abandoned person", failure, OnboardingMessages.CreateAccountFailed);
        }
    }

    private static async Task<bool> RemoveAbandonedAsync(
        PlatformDbContext database,
        Guid personId,
        string verifiedPhone,
        DateTime now,
        CancellationToken cancellationToken)
    {
        await HouseholdLocks.LockPersonAsync(database, personId, cancellationToken);

        // The lookup ran in another transaction, so judge the row again under the lock.
        var person = await ExistingPeople(database, database.People.AsNoTracking().Where(row => row.Id == personId), now)
            .SingleOrDefaultAsync(cancellationToken);

        if (person is null)
        {
            return false;
        }

        if (!person.IsAbandonedSignupFrom(verifiedPhone))
        {
            throw person.EmailRefusal();
        }

        await UnregisteredPersonDeletes.DeleteAsync(database, personId, cancellationToken);

        return true;
    }

    /// <inheritdoc/>
    public async Task<int> DeleteUnclaimedCasesAsync(DateTimeOffset claimExpiredBefore, CancellationToken cancellationToken)
    {
        try
        {
            return await scopes.RunAsBackendAsync(
                    database => UnregisteredPersonDeletes.DeleteUnclaimedCasesAsync(
                        database,
                        claimExpiredBefore.UtcDateTime,
                        cancellationToken),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(UnclaimedCasesStep, failure, InternalErrorException.DefaultMessage);
        }
    }

    /// <summary>Creates the onboarding property, its person link and its initial valuation.</summary>
    /// <returns>The property id.</returns>
    /// <exception cref="InternalErrorException">The write was refused.</exception>
    public async Task<Guid> StartSessionAsync(
        Guid personId,
        EnrichedProperty enriched,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(enriched);

        try
        {
            return await scopes.RunAsBackendAsync(
                    _ => onboarding.StartOnboardingSession(
                        personId,
                        OnboardingRows.Property(enriched),
                        enriched.EstimatedValue,
                        ValueSourceOf(enriched),
                        cancellationToken),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(PropertyStep, failure, OnboardingMessages.CaseWriteFailed);
        }
    }

    /// <summary>Replaces the person's goal set.</summary>
    /// <exception cref="InternalErrorException">The write was refused.</exception>
    public async Task SaveGoalsAsync(
        Guid personId,
        IReadOnlyList<OnboardingGoal> goals,
        CancellationToken cancellationToken)
    {
        try
        {
            await scopes.RunAsBackendAsync(
                    _ => onboarding.SaveOnboardingGoals(personId, OnboardingRows.Goals(goals), cancellationToken),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(GoalsStep, failure, OnboardingMessages.CaseWriteFailed);
        }
    }

    /// <summary>Replaces the person's loan set and its links to the property.</summary>
    /// <exception cref="InternalErrorException">The write was refused.</exception>
    public async Task SaveLoansAsync(
        Guid personId,
        Guid propertyId,
        IReadOnlyList<OnboardingLoan> loans,
        CancellationToken cancellationToken)
    {
        try
        {
            await scopes.RunAsBackendAsync(
                    _ => onboarding.SaveOnboardingLoans(
                        personId,
                        OnboardingRows.Loans(loans),
                        propertyId,
                        cancellationToken),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(LoansStep, failure, OnboardingMessages.CaseWriteFailed);
        }
    }

    /// <summary>Writes contact PII together with its consent events.</summary>
    /// <returns><see langword="false"/> where the person row has gone, which the caller answers 404.</returns>
    /// <exception cref="InternalErrorException">The write was refused for any other reason.</exception>
    public async Task<bool> SaveContactAsync(
        Guid personId,
        OnboardingContact contact,
        string source,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contact);

        try
        {
            await scopes.RunAsBackendAsync(
                    _ => onboarding.SaveContactWithConsents(personId, Written(contact, source), cancellationToken),
                    cancellationToken);

            return true;
        }
        // Ordered first because P0002 is not a failure: it is the person row having
        // gone, which the caller answers with a 404. Behind the general catch it would
        // be logged as a refused write and answered 500.
        catch (PostgresException refusal) when (refusal.SqlState == NoPersonRow)
        {
            return false;
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(ContactStep, failure, OnboardingMessages.CreateAccountFailed);
        }
    }

    /// <inheritdoc/>
    public async Task<bool> CompleteRegistrationAsync(Guid personId, CancellationToken cancellationToken)
    {
        try
        {
            var stamped = await scopes.RunAsBackendAsync(
                    database => database.Database.ExecuteSqlRawAsync(
                        StampCompletion,
                        [RpcParameter.Uuid("person_id", personId)],
                        cancellationToken),
                    cancellationToken);

            return stamped > 0;
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(CompletionStep, failure, OnboardingMessages.RegistrationCompletionFailed);
        }
    }

    private static ContactConsentWrite Written(OnboardingContact contact, string source) =>
        new(
            contact.FirstName,
            contact.LastName,
            contact.Email,
            OnboardingRows.Consents(contact.Consents),
            source,
            contact.Phone);

    // Null for an estimate with no known source too, which the function refuses: the request
    // validation has already turned that body away, so reaching it here is a defect.
    private static string? ValueSourceOf(EnrichedProperty enriched) =>
        ValueSources.Of(enriched)?.WireValue();

    // No person id: the calculation step's person id is the bearer key to its case, and log text reaches Sentry unscrubbed.
    /// <summary>The 500 a refused write ends in: the SQLSTATE to the log, the message to the client.</summary>
    private InternalErrorException Failed(string step, Exception failure, string message) =>
        DbFailure.Failed(
            failure,
            (errorCode, dbMessage, hint) => LogWriteFailed(step, errorCode, dbMessage, hint),
            message);

    // ErrorCode rather than Code: the Sentry scrubber filters an exact `code` key,
    // because that is the spelling an OTP code arrives under.
    [LoggerMessage(
        EventId = 34,
        Level = LogLevel.Error,
        Message = "Onboarding: an onboarding write was refused {Step} {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogWriteFailed(
        string step,
        string? errorCode,
        string dbMessage,
        string? hint);
}

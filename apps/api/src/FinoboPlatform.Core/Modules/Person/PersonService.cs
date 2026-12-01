using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Person.Interfaces;

namespace FinoboPlatform.Core.Modules.Person;

/// <summary>
/// The caller's profile and consent state. A null from the repository always means no person row,
/// so all four operations answer it with a 404. See <c>docs/api/modules/person.md</c>.
/// </summary>
public sealed class PersonService(IPersonRepository repository)
{
    /// <summary>
    /// Where the preference centre's consent writes are recorded as coming from. One of the
    /// three values <c>consent_event_source_chk</c> allows.
    /// </summary>
    private const string PreferenceCenter = "preference_center";

    /// <summary>The caller's person row.</summary>
    /// <exception cref="NotFoundException">The caller has no person row.</exception>
    public async Task<PersonProfile> GetPersonAsync(Guid authUserId, CancellationToken cancellationToken) =>
        await repository.FindAsync(authUserId, cancellationToken)
        ?? throw new NotFoundException(PersonMessages.ProfileNotFound);

    /// <summary>Applies a partial profile update and answers with the stored row.</summary>
    /// <exception cref="NotFoundException">The caller has no person row.</exception>
    public async Task<PersonProfile> UpdatePersonAsync(
        Guid authUserId,
        PersonPatch patch,
        CancellationToken cancellationToken) =>
        await repository.UpdateAsync(authUserId, patch, cancellationToken)
        ?? throw new NotFoundException(PersonMessages.UpdateProfileNotFound);

    /// <summary>Every consent type's state, with the ones never decided reported as not granted.</summary>
    /// <exception cref="NotFoundException">The caller has no person row.</exception>
    public async Task<IReadOnlyList<ConsentDecision>> ListConsentsAsync(
        Guid authUserId,
        CancellationToken cancellationToken)
    {
        var recorded = await repository.ListConsentsAsync(authUserId, cancellationToken)
            ?? throw new NotFoundException(PersonMessages.ConsentListNotFound);

        return CompleteStateSet(recorded);
    }

    /// <summary>Records one consent decision.</summary>
    /// <exception cref="NotFoundException">The caller has no person row.</exception>
    public async Task<ConsentDecision> UpdateConsentAsync(
        Guid authUserId,
        ConsentType type,
        bool granted,
        CancellationToken cancellationToken) =>
        await repository.AppendConsentAsync(authUserId, type, granted, PreferenceCenter, cancellationToken)
        ?? throw new NotFoundException(PersonMessages.ConsentPersonNotFound);

    // One entry per known type, in display order, so the client never has to know that
    // an undecided type is simply absent from the event log.
    private static IReadOnlyList<ConsentDecision> CompleteStateSet(IReadOnlyList<ConsentDecision> recorded)
    {
        var byType = recorded.ToDictionary(decision => decision.Type, decision => decision.Granted);

        return [.. ConsentTypes.All.Select(type => new ConsentDecision(type, byType.GetValueOrDefault(type)))];
    }
}

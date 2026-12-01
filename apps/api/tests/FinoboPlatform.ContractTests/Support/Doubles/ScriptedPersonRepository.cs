using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Core.Modules.Person.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for the person module's database; the scope, policies and column grant are the integration suite's.</summary>
internal sealed class ScriptedPersonRepository : IPersonRepository
{
    /// <summary>The profile every read answers with, unless it is set to null.</summary>
    internal PersonProfile? Profile { get; set; } = PersonApiHost.StoredProfile;

    /// <summary>The consents the caller has actually recorded, or null for no person row.</summary>
    internal IReadOnlyList<ConsentDecision>? Recorded { get; set; } = [];

    /// <summary>Thrown instead of answering, for the failure paths.</summary>
    internal Exception? Failure { get; set; }

    /// <summary>The patch the last update was asked to apply.</summary>
    internal PersonPatch? LastPatch { get; private set; }

    /// <summary>What the last consent append was asked to record.</summary>
    internal (ConsentType Type, bool Granted, string Source)? LastAppend { get; private set; }

    /// <summary>Which account the last call was made for.</summary>
    internal Guid? LastAuthUserId { get; private set; }

    public Task<PersonProfile?> FindAsync(Guid authUserId, CancellationToken cancellationToken) =>
        Answer(authUserId, Profile);

    public Task<PersonProfile?> UpdateAsync(
        Guid authUserId,
        PersonPatch patch,
        CancellationToken cancellationToken)
    {
        LastPatch = patch;

        return Answer(authUserId, Profile);
    }

    public Task<IReadOnlyList<ConsentDecision>?> ListConsentsAsync(
        Guid authUserId,
        CancellationToken cancellationToken) =>
        Answer(authUserId, Recorded);

    public Task<ConsentDecision?> AppendConsentAsync(
        Guid authUserId,
        ConsentType type,
        bool granted,
        string source,
        CancellationToken cancellationToken)
    {
        LastAppend = (type, granted, source);

        return Answer(authUserId, Profile is null ? null : new ConsentDecision(type, granted));
    }

    private Task<T?> Answer<T>(Guid authUserId, T? value)
    {
        LastAuthUserId = authUserId;

        return Failure is null ? Task.FromResult(value) : Task.FromException<T?>(Failure);
    }
}

using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Core.Modules.Person.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// A person store whose answers a test sets, so <c>PersonService</c>'s decisions can
/// be read without a database.
/// </summary>
internal sealed class RecordingPersonRepository : IPersonRepository
{
    /// <summary>What the read and the update both answer with. Null is "no person row".</summary>
    internal PersonProfile? Profile { get; set; }

    /// <summary>What the consent list answers with. Null is a refused read.</summary>
    internal IReadOnlyList<ConsentDecision>? Recorded { get; set; }

    /// <summary>What the consent append answers with. Null is a refused write.</summary>
    internal ConsentDecision? Appended { get; set; }

    /// <summary>The source the service passed to the last append.</summary>
    internal string? AppendedSource { get; private set; }

    /// <summary>Answers with <see cref="Profile"/>.</summary>
    public Task<PersonProfile?> FindAsync(Guid authUserId, CancellationToken cancellationToken) =>
        Task.FromResult(Profile);

    /// <summary>Answers with <see cref="Profile"/>; the patch is not applied.</summary>
    public Task<PersonProfile?> UpdateAsync(
        Guid authUserId,
        PersonPatch patch,
        CancellationToken cancellationToken) =>
        Task.FromResult(Profile);

    /// <summary>Answers with <see cref="Recorded"/>.</summary>
    public Task<IReadOnlyList<ConsentDecision>?> ListConsentsAsync(
        Guid authUserId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Recorded);

    /// <summary>Keeps the source in <see cref="AppendedSource"/> and answers with <see cref="Appended"/>.</summary>
    public Task<ConsentDecision?> AppendConsentAsync(
        Guid authUserId,
        ConsentType type,
        bool granted,
        string source,
        CancellationToken cancellationToken)
    {
        AppendedSource = source;

        return Task.FromResult(Appended);
    }
}

namespace FinoboPlatform.Core.Modules.Person.Interfaces;

/// <summary>
/// Everything the person module reads and writes, as the signed-in person. <see langword="null"/>
/// always means no <c>platform.person</c> row; <see cref="PersonService"/> decides what that answers.
/// </summary>
public interface IPersonRepository
{
    /// <summary>The caller's person row.</summary>
    /// <exception cref="Errors.InternalErrorException">The read was refused — deliberately not "no row".</exception>
    Task<PersonProfile?> FindAsync(Guid authUserId, CancellationToken cancellationToken);

    /// <summary>Applies <paramref name="patch"/> and answers with the stored row.</summary>
    /// <exception cref="Errors.ForbiddenException">A column outside the update grant reached the statement.</exception>
    Task<PersonProfile?> UpdateAsync(Guid authUserId, PersonPatch patch, CancellationToken cancellationToken);

    /// <summary>The consents the caller has recorded; types never decided are absent, not false.</summary>
    /// <exception cref="Errors.InternalErrorException">The read was refused — deliberately not "no row".</exception>
    Task<IReadOnlyList<ConsentDecision>?> ListConsentsAsync(Guid authUserId, CancellationToken cancellationToken);

    /// <summary>
    /// Appends one consent event and answers with the stored decision. The person comes from
    /// <c>auth.uid()</c> and the policy version from the registry, so neither is a parameter.
    /// </summary>
    Task<ConsentDecision?> AppendConsentAsync(
        Guid authUserId,
        ConsentType type,
        bool granted,
        string source,
        CancellationToken cancellationToken);
}

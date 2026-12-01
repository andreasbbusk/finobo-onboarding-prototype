using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for the account-to-person link in a host with no Postgres.</summary>
internal sealed class ScriptedPersonProvisioner(Guid personId) : IPersonProvisioner
{
    private readonly List<Guid> _unlinked = [];

    /// <summary>Every identity it was asked to provision, in order.</summary>
    internal List<ProvisionedIdentity> Provisioned { get; } = [];

    /// <summary>Every unclaimed person it was asked to create, in order.</summary>
    internal List<UnclaimedPerson> Created { get; } = [];

    /// <summary>Every pair it was asked to link, in order.</summary>
    internal List<(Guid PersonId, Guid AuthUserId)> Linked { get; } = [];

    /// <summary>Every account it was asked to detach, in order.</summary>
    internal IReadOnlyList<Guid> Unlinked => _unlinked;

    /// <summary>What <see cref="ProvisionAsync"/> throws instead of answering, or null.</summary>
    internal Exception? ProvisionFailure { get; set; }

    /// <summary>What <see cref="UnlinkAsync"/> throws instead of answering, or null.</summary>
    internal Exception? UnlinkFailure { get; set; }

    /// <summary>What <see cref="CreateAsync"/> throws instead of answering, or null.</summary>
    internal Exception? CreateFailure { get; set; }

    /// <summary>What <see cref="LinkAsync"/> throws instead of answering, or null.</summary>
    internal Exception? LinkFailure { get; set; }

    /// <inheritdoc/>
    public Task<Guid> ProvisionAsync(ProvisionedIdentity identity, CancellationToken cancellationToken)
    {
        Provisioned.Add(identity);

        return ProvisionFailure is null ? Task.FromResult(personId) : Task.FromException<Guid>(ProvisionFailure);
    }

    /// <inheritdoc/>
    public Task<Guid> CreateAsync(UnclaimedPerson person, CancellationToken cancellationToken)
    {
        Created.Add(person);

        return CreateFailure is null ? Task.FromResult(personId) : Task.FromException<Guid>(CreateFailure);
    }

    /// <inheritdoc/>
    public Task LinkAsync(Guid person, Guid authUserId, string email, CancellationToken cancellationToken)
    {
        Linked.Add((person, authUserId));

        return LinkFailure is null ? Task.CompletedTask : Task.FromException(LinkFailure);
    }

    /// <inheritdoc/>
    public Task UnlinkAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        _unlinked.Add(authUserId);

        return UnlinkFailure is null ? Task.CompletedTask : Task.FromException(UnlinkFailure);
    }
}

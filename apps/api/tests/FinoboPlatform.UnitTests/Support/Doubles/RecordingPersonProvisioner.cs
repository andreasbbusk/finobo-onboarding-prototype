using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>The account-to-person link, keeping what it was told.</summary>
internal sealed class RecordingPersonProvisioner : IPersonProvisioner
{
    /// <summary>The person id it answers every provisioning call with.</summary>
    internal static readonly Guid PersonId = Guid.Parse("7d2e5a90-1c44-4b6f-8e03-9a1f2c7b6d55");

    private readonly List<ProvisionedIdentity> _provisioned = [];
    private readonly List<UnclaimedPerson> _created = [];
    private readonly List<Guid> _unlinked = [];
    private readonly List<(Guid PersonId, Guid AuthUserId)> _linked = [];
    private readonly List<string> _linkedAddresses = [];

    /// <summary>Every identity it was asked to provision, in order.</summary>
    internal IReadOnlyList<ProvisionedIdentity> Provisioned => _provisioned;

    /// <summary>Every unclaimed person it was asked to create, in order.</summary>
    internal IReadOnlyList<UnclaimedPerson> Created => _created;

    /// <summary>Every account it was asked to detach, in order.</summary>
    internal IReadOnlyList<Guid> Unlinked => _unlinked;

    /// <summary>Every pair it was asked to link, in order.</summary>
    internal IReadOnlyList<(Guid PersonId, Guid AuthUserId)> Linked => _linked;

    /// <summary>The address each link was asked to find on the row, in call order.</summary>
    internal IReadOnlyList<string> LinkedAddresses => _linkedAddresses;

    /// <summary>What <see cref="ProvisionAsync"/> throws instead of answering, or null.</summary>
    internal Exception? ProvisionFailure { get; set; }

    /// <summary>What <see cref="UnlinkAsync"/> throws instead of answering, or null.</summary>
    internal Exception? UnlinkFailure { get; set; }

    /// <summary>What <see cref="CreateAsync"/> throws instead of answering, or null.</summary>
    internal Exception? CreateFailure { get; set; }

    /// <summary>What <see cref="LinkAsync"/> throws instead of answering, or null.</summary>
    internal Exception? LinkFailure { get; set; }

    // The detach and the delete go to different doubles, so counting afterwards passes either order.
    /// <summary>Run at the moment <see cref="UnlinkAsync"/> is called, before it answers.</summary>
    internal Action? WhenUnlinked { get; set; }

    /// <inheritdoc/>
    public Task<Guid> ProvisionAsync(ProvisionedIdentity identity, CancellationToken cancellationToken)
    {
        _provisioned.Add(identity);

        return ProvisionFailure is null ? Task.FromResult(PersonId) : Task.FromException<Guid>(ProvisionFailure);
    }

    /// <inheritdoc/>
    public Task<Guid> CreateAsync(UnclaimedPerson person, CancellationToken cancellationToken)
    {
        _created.Add(person);

        return CreateFailure is null ? Task.FromResult(PersonId) : Task.FromException<Guid>(CreateFailure);
    }

    /// <inheritdoc/>
    public Task LinkAsync(Guid personId, Guid authUserId, string email, CancellationToken cancellationToken)
    {
        _linked.Add((personId, authUserId));
        _linkedAddresses.Add(email);

        return LinkFailure is null ? Task.CompletedTask : Task.FromException(LinkFailure);
    }

    /// <inheritdoc/>
    public Task UnlinkAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        _unlinked.Add(authUserId);
        WhenUnlinked?.Invoke();

        return UnlinkFailure is null ? Task.CompletedTask : Task.FromException(UnlinkFailure);
    }
}

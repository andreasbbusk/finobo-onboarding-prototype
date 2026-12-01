using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for the contact columns of <c>platform.person</c>.</summary>
internal sealed class ScriptedPersonContactLookup(PersonContact? contact) : IPersonContactLookup
{
    private readonly List<Guid> _asked = [];

    /// <summary>The accounts whose row was read, in order.</summary>
    internal IReadOnlyList<Guid> Asked => _asked;

    /// <summary>What the row answers with; <see langword="null"/> is an account with no row.</summary>
    internal PersonContact? Contact { get; set; } = contact;

    /// <inheritdoc/>
    public Task<PersonContact?> FindContactAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        _asked.Add(authUserId);

        return Task.FromResult(Contact);
    }
}

using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Answers the contact details a caller's person row holds.</summary>
internal sealed class ScriptedPersonContact : IPersonContactLookup
{
    /// <summary>What the row answers with; <see langword="null"/> is an account with no row.</summary>
    internal PersonContact? Contact { get; set; } = new(IdentityFixtures.Username, Phone: null);

    /// <inheritdoc/>
    public Task<PersonContact?> FindContactAsync(Guid authUserId, CancellationToken cancellationToken) =>
        Task.FromResult(Contact);
}

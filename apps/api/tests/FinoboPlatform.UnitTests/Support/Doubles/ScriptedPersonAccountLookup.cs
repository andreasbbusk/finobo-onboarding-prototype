using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Answers which account an address is registered on.</summary>
internal sealed class ScriptedPersonAccountLookup : IPersonAccountLookup
{
    /// <summary>The person row the scripted address resolves to.</summary>
    internal static readonly Guid PersonId = Guid.Parse("d4c9a1f6-3b28-4e57-9a10-6f2e8b5c7d31");

    /// <summary>Who the address belongs to; <see langword="null"/> is an address with no account.</summary>
    internal RegisteredPerson? Registered { get; set; } = new(PersonId, IdentityFixtures.AccountId);

    /// <inheritdoc/>
    public Task<RegisteredPerson?> FindByAddressAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(Registered);
}

using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for the address-to-account read on <c>platform.person</c>.</summary>
internal sealed class ScriptedPersonAccountLookup(RegisteredPerson? registered) : IPersonAccountLookup
{
    /// <summary>Who the address belongs to; <see langword="null"/> is an address with no account.</summary>
    internal RegisteredPerson? Registered { get; set; } = registered;

    /// <inheritdoc/>
    public Task<RegisteredPerson?> FindByAddressAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(Registered);
}

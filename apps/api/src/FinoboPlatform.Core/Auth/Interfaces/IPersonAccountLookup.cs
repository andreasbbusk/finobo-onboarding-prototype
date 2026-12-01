namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>The account behind an email address, for a caller with no session.</summary>
public interface IPersonAccountLookup
{
    /// <summary>The person row registered on <paramref name="email"/>, matched without regard to case.</summary>
    /// <returns><see langword="null"/> where no account carries the address, or more than one does (D143).</returns>
    Task<RegisteredPerson?> FindByAddressAsync(string email, CancellationToken cancellationToken);
}

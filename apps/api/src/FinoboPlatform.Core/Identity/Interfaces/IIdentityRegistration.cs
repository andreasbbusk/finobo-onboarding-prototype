using FinoboPlatform.Core.Identity.Results;

namespace FinoboPlatform.Core.Identity.Interfaces;

/// <summary>The provider's registration flow, two requests around a mailed code. See <c>docs/api/shared/entra.md</c>.</summary>
public interface IIdentityRegistration
{
    /// <summary>Opens a registration for <paramref name="email"/> and asks the provider to mail its code.</summary>
    /// <returns>The handle the confirmation presents, or a <see cref="Failures.IdentityErrorCodes.UserAlreadyExists"/> refusal.</returns>
    Task<RegistrationResult> StartAsync(
        string email,
        string firstName,
        string lastName,
        CancellationToken cancellationToken);

    /// <summary>Asks the provider to mail the pending code again, on a registration still open.</summary>
    /// <returns>A fresh handle, which replaces the one presented.</returns>
    Task<RegistrationResult> ResendCodeAsync(string continuationToken, CancellationToken cancellationToken);

    /// <summary>Redeems the mailed code and finishes the registration with the given password.</summary>
    /// <param name="password">Never shown to the customer; the provider will not finish on a code alone (D145).</param>
    /// <returns>The session the finished registration issued, or the refusal that stopped it.</returns>
    Task<RegistrationResult> CompleteAsync(
        string continuationToken,
        string code,
        string password,
        CancellationToken cancellationToken);
}

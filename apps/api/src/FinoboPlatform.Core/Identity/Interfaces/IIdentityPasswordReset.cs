using FinoboPlatform.Core.Identity.Results;

namespace FinoboPlatform.Core.Identity.Interfaces;

/// <summary>The provider's password-reset flow, three calls so the revoke fits before the last. See <c>docs/api/shared/entra.md</c>.</summary>
public interface IIdentityPasswordReset
{
    /// <summary>Opens a reset for <paramref name="email"/> and asks the provider to mail its code.</summary>
    /// <returns>The handle the confirmation presents; a refusal here must not be disclosed.</returns>
    Task<PasswordResetResult> StartAsync(string email, CancellationToken cancellationToken);

    /// <summary>Presents the mailed code, which is the step that proves the address.</summary>
    /// <returns>A fresh handle, which replaces the one presented.</returns>
    Task<PasswordResetResult> RedeemCodeAsync(
        string continuationToken,
        string code,
        CancellationToken cancellationToken);

    /// <summary>Writes the new password and waits for the provider to report it applied.</summary>
    /// <returns>Success only where the provider reported it; still working at the deadline is a statusless failure.</returns>
    Task<PasswordResetResult> SubmitPasswordAsync(
        string continuationToken,
        string password,
        CancellationToken cancellationToken);
}

using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Core.Auth.Callers;

/// <summary>
/// The request-scoped <see cref="IAuthContext"/>, filled in by the authentication guard.
/// See <c>docs/api/shared/auth-guards.md</c>.
/// </summary>
public sealed class AuthContext : IAuthContext
{
    private AuthenticatedCaller? _caller;

    /// <inheritdoc/>
    public AuthenticatedCaller Caller => _caller ?? throw new UnauthorizedException();

    /// <summary>Records the caller an authentication guard just verified.</summary>
    /// <exception cref="InvalidOperationException">A caller was already established.</exception>
    public void Establish(AuthenticatedCaller caller)
    {
        ArgumentNullException.ThrowIfNull(caller);

        // A second call is either a duplicated convention on one endpoint or a module
        // forging an identity, and a silent overwrite would hide both.
        if (_caller is not null)
        {
            throw new InvalidOperationException("The request already has an established caller.");
        }

        _caller = caller;
    }
}

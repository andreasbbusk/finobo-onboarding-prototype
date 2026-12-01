using FinoboPlatform.Core.Auth.Callers;

namespace FinoboPlatform.Core.Auth.Interfaces;

/// <summary>
/// The request's identity, always present. A null object rather than a nullable field, so
/// reading <see cref="Caller"/> with no guard in front of it gets a 401.
/// </summary>
public interface IAuthContext
{
    /// <summary>The caller this request proved itself as.</summary>
    /// <exception cref="Errors.UnauthorizedException">No guard established one.</exception>
    AuthenticatedCaller Caller { get; }
}

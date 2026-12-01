using FinoboPlatform.Core.Auth.Callers;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>
/// Who the auth provider says this is, and the session it issued. The module's own shape, so no
/// wire shape moves when the provider is replaced.
/// </summary>
/// <param name="Session">The tokens. Every issuing path in this module sets them.</param>
public sealed record Authentication(AuthenticatedUser User, IssuedSession? Session);

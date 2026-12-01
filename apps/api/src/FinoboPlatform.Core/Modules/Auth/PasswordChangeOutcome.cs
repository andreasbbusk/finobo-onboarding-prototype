namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>Tells a 401 from <c>PATCH /auth/password</c> which password to sign back in with.</summary>
/// <param name="PasswordChanged">Whether the directory took the new password.</param>
public sealed record PasswordChangeOutcome(bool PasswordChanged);

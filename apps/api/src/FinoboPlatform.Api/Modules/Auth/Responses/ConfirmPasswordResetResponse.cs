using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>The account whose password was just reset, signed in on the one it chose.</summary>
/// <param name="User">The account the reset was for.</param>
/// <param name="Session">A fresh token pair. Every session the account held before the reset is revoked.</param>
public sealed record ConfirmPasswordResetResponse(
    [property: JsonPropertyName("user")] AuthUser User,
    [property: JsonPropertyName("session")] AuthSession Session)
{
    /// <summary>The published shape of a completed reset.</summary>
    internal static ConfirmPasswordResetResponse From(Authentication authentication)
    {
        var login = LoginResponse.From(authentication);

        return new ConfirmPasswordResetResponse(login.User, login.Session);
    }
}

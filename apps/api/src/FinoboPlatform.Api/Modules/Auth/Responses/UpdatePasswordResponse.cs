using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>The same account, signed in again on the password it just chose.</summary>
/// <param name="User">The account whose password changed.</param>
/// <param name="Session">A replacement token pair. Every session the account held, this one included, is revoked.</param>
public sealed record UpdatePasswordResponse(
    [property: JsonPropertyName("user")] AuthUser User,
    [property: JsonPropertyName("session")] AuthSession Session)
{
    /// <summary>The published shape of a rotated password.</summary>
    internal static UpdatePasswordResponse From(Authentication authentication)
    {
        var login = LoginResponse.From(authentication);

        return new UpdatePasswordResponse(login.User, login.Session);
    }
}

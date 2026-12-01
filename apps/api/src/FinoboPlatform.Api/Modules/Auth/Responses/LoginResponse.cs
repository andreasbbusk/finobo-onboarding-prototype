using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>Who signed in, and the session they were given.</summary>
/// <param name="User">The signed-in account: its id and email address.</param>
/// <param name="Session">The access and refresh tokens, and when the access token expires.</param>
public sealed record LoginResponse(
    [property: JsonPropertyName("user")] AuthUser User,
    [property: JsonPropertyName("session")] AuthSession Session)
{
    /// <summary>The published shape of a completed sign-in.</summary>
    internal static LoginResponse From(Authentication authentication) =>
        new(AuthUser.From(Require(authentication).User), AuthSession.From(authentication.Session!));

    // The session is non-null by the time an endpoint maps one: the service refuses a
    // sign-in that produced none with a 401 before it returns.
    private static Authentication Require(Authentication authentication)
    {
        ArgumentNullException.ThrowIfNull(authentication);
        ArgumentNullException.ThrowIfNull(authentication.Session);

        return authentication;
    }
}

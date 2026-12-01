using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>The account the registration created, and the session it was issued.</summary>
/// <param name="User">The new account: its id and email address.</param>
/// <param name="Session">The access and refresh tokens, and when the access token expires.</param>
public sealed record ConfirmSignUpResponse(
    [property: JsonPropertyName("user")] AuthUser User,
    [property: JsonPropertyName("session")] AuthSession Session)
{
    /// <summary>The published shape of a confirmed registration.</summary>
    internal static ConfirmSignUpResponse From(Authentication authentication)
    {
        var login = LoginResponse.From(authentication);

        return new ConfirmSignUpResponse(login.User, login.Session);
    }
}

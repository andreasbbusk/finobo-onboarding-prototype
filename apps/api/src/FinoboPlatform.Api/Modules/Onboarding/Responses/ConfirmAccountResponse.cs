using System.Text.Json.Serialization;
using ApiAuth = FinoboPlatform.Api.Modules.Auth.Responses;

namespace FinoboPlatform.Api.Modules.Onboarding.Responses;

/// <summary>The account the funnel produced, and the session it was issued.</summary>
/// <param name="User">The new account: its id and email address.</param>
/// <param name="Session">The access and refresh tokens, and when the access token expires.</param>
public sealed record ConfirmAccountResponse(
    [property: JsonPropertyName("user")] ApiAuth.AuthUser User,
    [property: JsonPropertyName("session")] ApiAuth.AuthSession Session)
{
    /// <summary>The published shape of a confirmed funnel account.</summary>
    internal static ConfirmAccountResponse From(Core.Modules.Auth.Authentication authentication)
    {
        var confirmed = ApiAuth.ConfirmSignUpResponse.From(authentication);

        return new ConfirmAccountResponse(confirmed.User, confirmed.Session);
    }
}

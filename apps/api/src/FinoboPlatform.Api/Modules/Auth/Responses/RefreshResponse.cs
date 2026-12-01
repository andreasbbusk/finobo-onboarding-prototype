using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>The same account, with fresh tokens.</summary>
/// <param name="User">The account the refresh token belonged to.</param>
/// <param name="Session">A replacement token pair; its refresh token takes the place of the one presented.</param>
public sealed record RefreshResponse(
    [property: JsonPropertyName("user")] AuthUser User,
    [property: JsonPropertyName("session")] AuthSession Session)
{
    /// <summary>The published shape of a refreshed session.</summary>
    internal static RefreshResponse From(Authentication authentication)
    {
        var login = LoginResponse.From(authentication);

        return new RefreshResponse(login.User, login.Session);
    }
}

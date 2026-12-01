using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>The session tokens a client holds on to. Returned in the body, never as a cookie.</summary>
/// <param name="AccessToken">Sent as <c>Authorization: Bearer</c> on later calls.</param>
/// <param name="RefreshToken">Exchanged at <c>POST /auth/refresh</c>.</param>
/// <param name="ExpiresAt">Expiry as Unix seconds, or null when unknown.</param>
public sealed record AuthSession(
    [property: JsonPropertyName("accessToken")] string AccessToken,
    [property: JsonPropertyName("refreshToken")] string RefreshToken,
    [property: JsonPropertyName("expiresAt")] long? ExpiresAt)
{
    /// <summary>The published shape of an issued session.</summary>
    internal static AuthSession From(IssuedSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        return new AuthSession(session.AccessToken, session.RefreshToken, session.ExpiresAt);
    }
}

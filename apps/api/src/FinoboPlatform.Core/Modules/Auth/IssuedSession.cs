namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>
/// A session as clients hold it: two opaque tokens and when the first one dies. Returned in
/// the response body — this API sets no cookie.
/// </summary>
/// <param name="AccessToken">Presented as <c>Authorization: Bearer</c> on later calls.</param>
/// <param name="RefreshToken">Exchanged at <c>POST /auth/refresh</c>.</param>
/// <param name="ExpiresAt">Expiry as Unix seconds, or null. The one place the contract's nullability is applied.</param>
public sealed record IssuedSession(string AccessToken, string RefreshToken, long? ExpiresAt);

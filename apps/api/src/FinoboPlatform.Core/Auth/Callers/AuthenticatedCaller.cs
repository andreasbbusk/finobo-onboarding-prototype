namespace FinoboPlatform.Core.Auth.Callers;

// Nested rather than four positional members: a transposed email and accessToken would compile
// and authenticate the wrong thing.
/// <summary>Who is making this request, and the token they proved it with.</summary>
/// <param name="User">The account behind the token.</param>
/// <param name="AccessToken">Presented onward by calls that act for the caller; it never reaches Postgres.</param>
public sealed record AuthenticatedCaller(AuthenticatedUser User, string AccessToken);

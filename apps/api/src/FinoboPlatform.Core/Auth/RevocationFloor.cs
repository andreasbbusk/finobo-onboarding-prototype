namespace FinoboPlatform.Core.Auth;

/// <summary>The instant before which access tokens are refused. See <c>docs/api/shared/auth-guards.md</c>.</summary>
public static class RevocationFloor
{
    /// <summary>How far the tenant backdates a token's <c>iat</c>; measured, see <c>docs/api/shared/entra.md</c>.</summary>
    public static readonly TimeSpan IssuanceBackdate = TimeSpan.FromSeconds(301);

    /// <summary>The floor to record for a revocation at <paramref name="revokedAt"/>.</summary>
    /// <returns>Truncated to whole seconds like <c>iat</c>, or it refuses a session issued in the same second.</returns>
    public static DateTimeOffset From(DateTimeOffset revokedAt) =>
        revokedAt - TimeSpan.FromTicks(revokedAt.UtcTicks % TimeSpan.TicksPerSecond);

    /// <summary>Whether <paramref name="floor"/> refuses a token whose <c>iat</c> is <paramref name="issuedAt"/>.</summary>
    /// <param name="floor">The person's floor; <see langword="null"/> refuses nothing.</param>
    /// <param name="issuedAt">The token's <c>iat</c>, uncorrected.</param>
    public static bool Refuses(DateTimeOffset? floor, DateTimeOffset issuedAt) =>
        floor is { } since && issuedAt + IssuanceBackdate < since;
}

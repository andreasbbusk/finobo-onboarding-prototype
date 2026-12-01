using Microsoft.IdentityModel.JsonWebTokens;

namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>The account a just-issued access token belongs to.</summary>
/// <param name="AccountId">The <c>oid</c> claim, since the id token's <c>sub</c> is pairwise.</param>
/// <param name="Username">The <c>preferred_username</c> claim; the token carries no <c>email</c>.</param>
internal sealed record IssuedTokenAccount(Guid AccountId, string? Username)
{
    private const string ObjectIdClaim = "oid";

    private const string UsernameClaim = "preferred_username";

    /// <summary>Reads the account off a token just issued by the tenant.</summary>
    /// <returns><see langword="null"/> where the token is unreadable or carries no usable <c>oid</c>.</returns>
    // Not validated: it came over TLS from the tenant's token endpoint; the customer scheme validates it on use.
    internal static IssuedTokenAccount? Read(string accessToken)
    {
        JsonWebToken token;

        try
        {
            token = new JsonWebToken(accessToken);
        }
        catch (ArgumentException)
        {
            return null;
        }

        if (!token.TryGetClaim(ObjectIdClaim, out var objectId) || !Guid.TryParse(objectId.Value, out var accountId))
        {
            return null;
        }

        return new IssuedTokenAccount(
            accountId,
            token.TryGetClaim(UsernameClaim, out var username) ? username.Value : null);
    }
}

using System.Text;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>An unsigned JWT-shaped token; enough because the subject reads the token rather than validating it.</summary>
internal static class UnsignedToken
{
    /// <summary>A token carrying <paramref name="accountId"/> as its <c>oid</c>.</summary>
    /// <param name="username">Published as <c>preferred_username</c>, or omitted when null.</param>
    internal static string For(Guid accountId, string? username)
    {
        var payload = new JsonObject
        {
            ["oid"] = accountId.ToString(),
            ["tid"] = "1f5b0e73-a2c4-4e08-9d6c-3a91c6f527b4",
            ["ver"] = "2.0",
        };

        if (username is not null)
        {
            payload["preferred_username"] = username;
        }

        return $"{Segment(new JsonObject { ["alg"] = "none", ["typ"] = "JWT" })}.{Segment(payload)}.";
    }

    private static string Segment(JsonObject value) =>
        Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(value.ToJsonString()));
}

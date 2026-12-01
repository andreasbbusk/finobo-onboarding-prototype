using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>The caller, as their own session describes them.</summary>
/// <param name="User">The account behind the bearer token.</param>
public sealed record MeResponse([property: JsonPropertyName("user")] AuthUser User)
{
    /// <summary>The published shape of the caller's own account.</summary>
    internal static MeResponse From(Guid accountId, string? email) =>
        new(new AuthUser(accountId.ToString(), email));
}

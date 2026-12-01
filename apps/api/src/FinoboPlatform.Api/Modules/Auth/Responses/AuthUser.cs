using System.Text.Json.Serialization;
using FinoboPlatform.Core.Auth.Callers;

namespace FinoboPlatform.Api.Modules.Auth.Responses;

// ResponseContract's unevaluatedProperties: false catches a third key being added.
/// <summary>The account, as clients are told about it.</summary>
/// <param name="Id">The account's unique id.</param>
/// <param name="Email">The account's email address, or null for a phone-only account.</param>
public sealed record AuthUser(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("email")] string? Email)
{
    /// <summary>The published shape of an authenticated user.</summary>
    internal static AuthUser From(AuthenticatedUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return new AuthUser(user.Id.ToString(), user.Email);
    }
}

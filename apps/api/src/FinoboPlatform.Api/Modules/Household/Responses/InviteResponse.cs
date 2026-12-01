using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Household;

namespace FinoboPlatform.Api.Modules.Household.Responses;

/// <summary>The caller's household's live invite. No token — this is a read, not the accept link.</summary>
/// <param name="Email">The invited address, joined from the invited person.</param>
/// <param name="ExpiresAt">When the invite stops being acceptable.</param>
/// <param name="CreatedAt">When it was sent.</param>
public sealed record InviteResponse(
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("expires_at")] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt)
{
    /// <summary>The published shape of a core invite snapshot.</summary>
    internal static InviteResponse From(HouseholdInviteSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        return new InviteResponse(snapshot.Email, snapshot.ExpiresAt, snapshot.CreatedAt);
    }
}

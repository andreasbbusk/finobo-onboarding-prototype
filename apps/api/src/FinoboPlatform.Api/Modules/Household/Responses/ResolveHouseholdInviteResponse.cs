using System.Text.Json.Serialization;
using FinoboPlatform.Core.Invites;

namespace FinoboPlatform.Api.Modules.Household.Responses;

/// <summary>
/// Whether the invitee already has a login. No email, no token — this is a public lookup.
/// </summary>
/// <param name="HasLogin">True when the invited person has an account of their own.</param>
public sealed record ResolveHouseholdInviteResponse(
    [property: JsonPropertyName("has_login")] bool HasLogin)
{
    /// <summary>The published shape of a landing lookup.</summary>
    internal static ResolveHouseholdInviteResponse From(InviteLanding landing)
    {
        ArgumentNullException.ThrowIfNull(landing);

        return new ResolveHouseholdInviteResponse(landing.HasLogin);
    }
}

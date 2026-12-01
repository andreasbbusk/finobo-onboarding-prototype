using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Household;

namespace FinoboPlatform.Api.Modules.Household.Responses;

/// <summary>
/// The caller's household. Every key is always present; the arrays are empty rather than
/// null, and <c>invite</c> is null where there is no live invite.
/// </summary>
/// <param name="Id">The household's id.</param>
/// <param name="Adults">The household's adult members.</param>
/// <param name="Children">The household's children.</param>
/// <param name="Invite">The household's live invite, or null.</param>
public sealed record GetHouseholdResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("adults")] IReadOnlyList<HouseholdPersonResponse> Adults,
    [property: JsonPropertyName("children")] IReadOnlyList<HouseholdPersonResponse> Children,
    [property: JsonPropertyName("invite")] InviteResponse? Invite)
{
    /// <summary>The published shape of a core household snapshot.</summary>
    internal static GetHouseholdResponse From(HouseholdSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        return new GetHouseholdResponse(
            snapshot.Id,
            [.. snapshot.Adults.Select(HouseholdPersonResponse.From)],
            [.. snapshot.Children.Select(HouseholdPersonResponse.From)],
            snapshot.Invite is { } invite ? InviteResponse.From(invite) : null);
    }
}

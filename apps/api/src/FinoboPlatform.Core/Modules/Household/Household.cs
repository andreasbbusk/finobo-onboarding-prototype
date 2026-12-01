namespace FinoboPlatform.Core.Modules.Household;

/// <summary>The caller's household as read, before age and seniority are derived.</summary>
/// <param name="Id">The household's id.</param>
/// <param name="Members">Everyone linked to it. Adults first, then children; oldest first within each group.</param>
/// <param name="Invite">The household's live invite, or null.</param>
public sealed record Household(Guid Id, IReadOnlyList<HouseholdMemberRow> Members, HouseholdInviteSnapshot? Invite = null);

namespace FinoboPlatform.Api.Modules.Household;

/// <summary>
/// The paths, the tag and the operation ids this module publishes. The operation id names
/// the client's route constant: <c>getHousehold</c> becomes <c>GET_HOUSEHOLD_ROUTE</c>.
/// </summary>
internal static class HouseholdRoutes
{
    /// <summary>The caller's household.</summary>
    internal const string Household = "/household";

    /// <summary>Add a person to the caller's household, relative to <see cref="Household"/>.</summary>
    internal const string Link = "/link";

    /// <summary>Remove a person from the caller's household, relative to <see cref="Household"/>.</summary>
    internal const string Unlink = "/unlink";

    /// <summary>Send or revoke the caller's household invite, relative to <see cref="Household"/>.</summary>
    internal const string Invite = "/invite";

    /// <summary>Accept an invite, relative to <see cref="Household"/>.</summary>
    internal const string AcceptInvite = "/invite/accept";

    /// <summary>Unlink the caller from their own household, relative to <see cref="Household"/>.</summary>
    internal const string Leave = "/leave";

    /// <summary>The OpenAPI tag every route here carries.</summary>
    internal const string Tag = "household";

    /// <summary>Operation id for <c>GET /household</c>.</summary>
    internal const string GetHouseholdOperation = "getHousehold";

    /// <summary>Operation id for <c>POST /household/link</c>.</summary>
    internal const string LinkPersonOperation = "linkHouseholdPerson";

    /// <summary>Operation id for <c>POST /household/unlink</c>.</summary>
    internal const string UnlinkPersonOperation = "unlinkHouseholdPerson";

    /// <summary>Operation id for <c>POST /household/invite</c>.</summary>
    internal const string CreateInviteOperation = "createHouseholdInvite";

    /// <summary>Operation id for <c>GET /household/invite</c> — the public landing lookup.</summary>
    internal const string ResolveInviteOperation = "resolveHouseholdInvite";

    /// <summary>Operation id for <c>DELETE /household/invite</c>.</summary>
    internal const string RevokeInviteOperation = "revokeHouseholdInvite";

    /// <summary>Operation id for <c>POST /household/invite/accept</c>.</summary>
    internal const string AcceptInviteOperation = "acceptHouseholdInvite";

    /// <summary>Operation id for <c>POST /household/leave</c>.</summary>
    internal const string LeaveHouseholdOperation = "leaveHousehold";
}

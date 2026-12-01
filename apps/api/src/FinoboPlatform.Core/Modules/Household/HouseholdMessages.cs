namespace FinoboPlatform.Core.Modules.Household;

/// <summary>
/// What the household module's failures reach the client and the operator with. Public because
/// the write raises its failure in <c>Infrastructure</c>, the only layer that can read a SQLSTATE.
/// </summary>
public static class HouseholdMessages
{
    /// <summary>500 from a provisioning write the database refused, with the SQLSTATE logged and none of it on the wire.</summary>
    public const string CreateFailed = "Failed to create household";

    /// <summary>500 from a read the database refused, with the SQLSTATE logged and none of it on the wire.</summary>
    public const string ReadFailed = "Failed to fetch household data";

    /// <summary>500 from a link write the database refused, with the SQLSTATE logged and none of it on the wire.</summary>
    public const string LinkFailed = "Failed to link household member";

    /// <summary>409 when the household already has the maximum number of adults.</summary>
    public const string AdultCapReached = "This household already has the maximum number of adults";

    /// <summary>409 when the household already has the maximum number of children.</summary>
    public const string ChildCapReached = "This household already has the maximum number of children";

    /// <summary>500 from a person patch write the database refused, with the SQLSTATE logged and none of it on the wire.</summary>
    public const string PatchFailed = "Failed to update household member";

    /// <summary>500 from an unlink write the database refused, with the SQLSTATE logged and none of it on the wire.</summary>
    public const string UnlinkFailed = "Failed to unlink household member";

    /// <summary>
    /// 400 from <c>POST /household/unlink</c>: the target has their own login, so removing
    /// them from the household is leaving, not unlinking — a separate route (PLAT-400).
    /// </summary>
    public const string AdultWithLoginCannotBeUnlinked = "A member with their own login cannot be unlinked; they must leave instead";

    /// <summary>
    /// 404 from <c>POST /household/unlink</c>, <c>PATCH /person/{id}</c> and the two
    /// economy reads: an unknown id, one belonging to another household, or — for
    /// economy — a child.
    /// </summary>
    public const string MemberNotFound = "Household member not found";

    /// <summary>400 from <c>PATCH /person/{id}</c>: nested <c>economy</c> is not valid for a child.</summary>
    public const string EconomyNotValidForChild = "economy is not valid for a child";

    /// <summary>400 from link and <c>PATCH /person/{id}</c>: a child has no job.</summary>
    public const string EmploymentNotValidForChild = "job_title and hired_on are not valid for a child";

    /// <summary>400 from <c>PATCH /person/{id}</c>: <c>is_part_time</c> is only valid for a child.</summary>
    public const string IsPartTimeNotValidForAdult = "is_part_time is only valid for a child";

    /// <summary>
    /// 400 from <c>PATCH /person/{id}</c>: email and phone stay on <c>PATCH /person</c> once
    /// that member has their own login.
    /// </summary>
    public const string ContactLockedByLogin = "email and phone cannot be changed for a person with their own login";

    /// <summary>400 from <c>PATCH /person/{id}</c>: a changed income where net would exceed gross.</summary>
    public const string EconomyNetExceedsGross = "net_income_monthly must not exceed gross_income_monthly";

    /// <summary>Send invite failed.</summary>
    public const string SendInviteFailed = "Failed to send household invite";

    /// <summary>Revoke invite failed.</summary>
    public const string RevokeInviteFailed = "Failed to revoke household invite";

    /// <summary>500 from <c>POST /household/invite</c> when the row was stored but the mail did not send.</summary>
    public const string SendInviteMailFailed = "Failed to send household invite email";

    /// <summary>The invite email is the caller's own.</summary>
    public const string InviteOwnEmailNotAllowed = "You cannot invite your own email address";

    /// <summary>The invite email is the other adult's.</summary>
    public const string InvitePartnersEmailNotAllowed = "That email already belongs to the other adult in this household";

    /// <summary>The household already has two adults with their own login.</summary>
    public const string HouseholdAlreadyHasTwoLoggedInAdults = "This household already has two adults with their own login; the other adult must leave before a new invite can be sent";

    /// <summary>404 from <c>GET /household/invite</c>. Unknown, expired, revoked and accepted share one message.</summary>
    public const string InviteNotFound = "This invite is no longer valid";

    /// <summary>500 when the landing lookup fails in the database.</summary>
    public const string ResolveInviteFailed = "Failed to resolve household invite";

    /// <summary>400 from link, person patch and invite send: the email is already on another person.</summary>
    public const string EmailAlreadyInUse = "The email address is already in use";

    /// <summary>400 from accept and signup-with-token: the token is blank, unknown, or already attached.</summary>
    public const string InviteTokenInvalid = "This invite link is not valid";

    /// <summary>400 from <c>POST /household/invite/accept</c>: the invite has expired.</summary>
    public const string InviteExpired = "This invite has expired";

    /// <summary>400 from <c>POST /household/invite/accept</c>: the invite was already accepted.</summary>
    public const string InviteAlreadyAccepted = "This invite has already been accepted";

    /// <summary>400 from <c>POST /household/invite/accept</c>: the invite was revoked.</summary>
    public const string InviteRevoked = "This invite has been revoked";

    /// <summary>400 from <c>POST /household/invite/accept</c>: the caller's account is not the person this invite names.</summary>
    public const string InviteCallerMismatch = "This invite was not sent to you";

    /// <summary>500 from an accept-invite write the database refused, with the SQLSTATE logged and none of it on the wire.</summary>
    public const string AcceptInviteFailed = "Failed to accept household invite";

    /// <summary>400 from <c>POST /household/leave</c>: the caller is the last adult with a login.</summary>
    public const string LastAdultWithLoginCannotLeave = "The last adult with a login cannot leave the household";

    /// <summary>500 from a leave write the database refused, with the SQLSTATE logged and none of it on the wire.</summary>
    public const string LeaveFailed = "Failed to leave household";
}

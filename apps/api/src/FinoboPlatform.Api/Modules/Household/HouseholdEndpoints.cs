using System.ComponentModel.DataAnnotations;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Modules.Household.Requests;
using FinoboPlatform.Api.Modules.Household.Responses;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Invites.Interfaces;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FinoboPlatform.Api.Modules.Household;

/// <summary>
/// The household module's HTTP surface: the caller's household, membership writes on it,
/// and the invite lifecycle. See <c>apps/api/docs/modules/household.md</c>.
/// </summary>
internal static class HouseholdEndpoints
{
    /// <summary>
    /// Maps <c>GET /household</c>, <c>POST /household/link</c>, <c>POST /household/unlink</c>,
    /// <c>GET</c>/<c>POST</c>/<c>DELETE /household/invite</c>, <c>POST /household/invite/accept</c>
    /// and <c>POST /household/leave</c>.
    /// </summary>
    internal static void MapHouseholdEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Unguarded: the mailed link has no session. The token is the credential.
        app.MapGet(HouseholdRoutes.Household + HouseholdRoutes.Invite, ResolveInvite)
            .WithTags(HouseholdRoutes.Tag)
            .WithName(HouseholdRoutes.ResolveInviteOperation)
            .RequireRateLimiting(RateLimits.HouseholdInviteResolve.Name);

        var household = app.MapGroup(HouseholdRoutes.Household)
            .WithTags(HouseholdRoutes.Tag)
            .RequireAuth();

        household.MapGet(string.Empty, GetHousehold).WithName(HouseholdRoutes.GetHouseholdOperation);
        household.MapPost(HouseholdRoutes.Link, LinkPerson).WithName(HouseholdRoutes.LinkPersonOperation);
        household.MapPost(HouseholdRoutes.Unlink, UnlinkPerson).WithName(HouseholdRoutes.UnlinkPersonOperation);
        household.MapPost(HouseholdRoutes.Invite, CreateInvite)
            .WithName(HouseholdRoutes.CreateInviteOperation)
            .RequireRateLimiting(RateLimits.HouseholdInviteSend.Name);
        household.MapDelete(HouseholdRoutes.Invite, RevokeInvite).WithName(HouseholdRoutes.RevokeInviteOperation);
        household.MapPost(HouseholdRoutes.AcceptInvite, AcceptInvite).WithName(HouseholdRoutes.AcceptInviteOperation);
        household.MapPost(HouseholdRoutes.Leave, LeaveHousehold).WithName(HouseholdRoutes.LeaveHouseholdOperation);
    }

    // No parameters, because the subject is the account behind the bearer token: there
    // is nothing a caller could ask for that is not already decided by who they are.
    private static async Task<Ok<GetHouseholdResponse>> GetHousehold(
        IAuthContext auth,
        IHouseholdService household,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auth);
        ArgumentNullException.ThrowIfNull(household);

        var snapshot = await household
            .GetHouseholdAsync(CallerId.Of(auth), cancellationToken);

        return TypedResults.Ok(GetHouseholdResponse.From(snapshot));
    }

    private static async Task<Ok<GetHouseholdResponse>> LinkPerson(
        LinkPersonRequest body,
        IAuthContext auth,
        IHouseholdService household,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(auth);
        ArgumentNullException.ThrowIfNull(household);

        var snapshot = await household.LinkPersonAsync(CallerId.Of(auth), body.ToMember(), cancellationToken);

        return TypedResults.Ok(GetHouseholdResponse.From(snapshot));
    }

    private static async Task<Ok<GetHouseholdResponse>> UnlinkPerson(
        UnlinkPersonRequest body,
        IAuthContext auth,
        IHouseholdService household,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(auth);
        ArgumentNullException.ThrowIfNull(household);

        var snapshot = await household.UnlinkPersonAsync(CallerId.Of(auth), body.PersonId, cancellationToken);

        return TypedResults.Ok(GetHouseholdResponse.From(snapshot));
    }

    /// <summary>Send. One live invite; a second call revokes the first.</summary>
    private static async Task<NoContent> CreateInvite(
        CreateInviteRequest body,
        IAuthContext auth,
        IInvite<HouseholdInvite> invite,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(auth);
        ArgumentNullException.ThrowIfNull(invite);

        await invite.CreateAsync(CallerId.Of(auth), body.ToInvite(), cancellationToken);

        return TypedResults.NoContent();
    }

    /// <summary>Revoke the caller's live invite.</summary>
    private static async Task<NoContent> RevokeInvite(
        IAuthContext auth,
        IInvite<HouseholdInvite> invite,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auth);
        ArgumentNullException.ThrowIfNull(invite);

        await invite.RevokeAsync(CallerId.Of(auth), cancellationToken);

        return TypedResults.NoContent();
    }

    /// <summary>Accept an invite by its raw token. The invitee is not yet a member.</summary>
    private static async Task<NoContent> AcceptInvite(
        AcceptInviteRequest body,
        IAuthContext auth,
        IInvite<HouseholdInvite> invite,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(auth);
        ArgumentNullException.ThrowIfNull(invite);

        await invite.AcceptAsync(CallerId.Of(auth), body.Token, cancellationToken);

        return TypedResults.NoContent();
    }

    /// <summary>Whether the invitee should sign in or sign up. A missing invite is 404.</summary>
    private static async Task<Ok<ResolveHouseholdInviteResponse>> ResolveInvite(
        [Required][MinLength(1)] string token,
        IInvite<HouseholdInvite> invite,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invite);

        var landing = await invite.FindLandingAsync(token, cancellationToken);

        return TypedResults.Ok(ResolveHouseholdInviteResponse.From(landing));
    }

    /// <summary>Unlink the caller from their own household.</summary>
    private static async Task<NoContent> LeaveHousehold(
        IAuthContext auth,
        IHouseholdService household,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auth);
        ArgumentNullException.ThrowIfNull(household);

        await household.LeaveAsync(CallerId.Of(auth), cancellationToken);

        return TypedResults.NoContent();
    }
}

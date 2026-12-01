using System.ComponentModel.DataAnnotations;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Modules.Meetings.Requests;
using FinoboPlatform.Api.Modules.Meetings.Responses;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Meetings;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FinoboPlatform.Api.Modules.Meetings;

/// <summary>The meetings module's HTTP surface: the meeting link's free times, and a booking of one.</summary>
internal static class MeetingsEndpoints
{
    /// <summary>Maps <c>GET /meetings/slots</c> and <c>POST /meetings/book</c>.</summary>
    internal static void MapMeetingsEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // No session on either: booking is offered before an account exists. The proof ties the
        // booking to a number the caller verified.
        var meetings = app.MapGroup(MeetingsRoutes.Meetings).WithTags(MeetingsRoutes.Tag);

        meetings.MapGet(MeetingsRoutes.Slots, GetSlotsAsync)
            .WithName(MeetingsRoutes.GetSlotsOperation)
            .RequireRateLimiting(RateLimits.MeetingSlots.Name);

        meetings.MapPost(MeetingsRoutes.Book, BookAsync)
            .WithName(MeetingsRoutes.BookOperation)
            .RequireRateLimiting(RateLimits.BookMeeting.Name)
            .RequirePhoneVerifiedProof();
    }

    /// <param name="monthOffset">Months past the current one, in Copenhagen time: 0 is this month.</param>
    private static async Task<Ok<GetMeetingSlotsResponse>> GetSlotsAsync(
        MeetingSlotsService slotsService,
        CancellationToken cancellationToken,
        [Range(0, MeetingCalendar.MaxMonthOffset)] int monthOffset = 0)
    {
        ArgumentNullException.ThrowIfNull(slotsService);

        var slots = await slotsService.GetSlotsAsync(monthOffset, cancellationToken);

        return TypedResults.Ok(GetMeetingSlotsResponse.From(slots));
    }

    private static async Task<Ok<BookMeetingResponse>> BookAsync(
        BookMeetingRequest body,
        IPhoneVerifiedProofContext proof,
        MeetingsService meetings,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(proof);
        ArgumentNullException.ThrowIfNull(meetings);
        ArgumentNullException.ThrowIfNull(response);

        var attendee = body.ToAttendee(proof.Proof.Phone);

        // A 200 queues the HubSpot contact write.
        if (!attendee.HasMarketingConsent)
        {
            throw new BadRequestException(MeetingMessages.MarketingConsentRequired);
        }

        // The sends run once the answer is out, still inside the request: a graceful shutdown waits for its completion
        // callbacks, and they run when the caller has left as well.
        var booking = await meetings.BookAsync(attendee, body.StartsAt, body.Placement, response.OnCompleted, cancellationToken);

        return TypedResults.Ok(BookMeetingResponse.From(booking));
    }
}

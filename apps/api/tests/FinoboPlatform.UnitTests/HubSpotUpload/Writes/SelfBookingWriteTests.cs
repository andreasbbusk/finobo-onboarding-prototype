using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.HubSpotUpload.Writes;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload.Writes;

public sealed class SelfBookingWriteTests
{
    private const string EventId = "AAMkAGI1AAAt9AHjAAA=";

    /// <summary>The consultant a Graph booking names, with the mail the owner lookup needs.</summary>
    private static readonly MeetingConsultant Consultant = new(Guid.Parse("0b1c2d3e-0000-4000-8000-000000000002"), "Louise", "louise@finobo.dk");

    // 10:00 in Copenhagen in winter, so HubSpot is sent 09:00 UTC.
    private static readonly DateTimeOffset StartsAt = new(2026, 11, 5, 10, 0, 0, TimeSpan.FromHours(1));

    // With milliseconds, so two bookings queued in the same second still differ.
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 20, 15, 0, 250, TimeSpan.FromHours(1));

    [Fact]
    public void A_booking_writes_diamant_the_self_booking_conversion_point_and_the_time_it_was_queued_and_nothing_else_to_the_contact()
    {
        var write = SelfBookingWrite.From(" Anna@Example.DK", Booking(MeetingBookingOutcome.Booked, EventId), Now);

        Assert.Equal("anna@example.dk", write.Email);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["leadtype__c"] = "Diamant",
                ["konverteringspunkt__c"] = "Diamant: Selvbook",
                [ContactPropertyNames.SelfBookedAt] = "1793733300250",
            },
            write.Properties);
    }

    [Fact]
    public void A_new_booking_carries_its_meeting_by_event_id_in_utc_and_its_consultant_without_an_owner_or_a_body()
    {
        var meeting = SelfBookingWrite.From("anna@example.dk", Booking(MeetingBookingOutcome.Booked, EventId), Now).Meeting;

        Assert.NotNull(meeting);
        Assert.Equal((EventId, Consultant.Id), (meeting.CalendarEventId, meeting.ConsultantId));
        Assert.Equal(
            new Dictionary<string, string>
            {
                [MeetingPropertyNames.Timestamp] = "2026-11-05T09:00:00Z",
                [MeetingPropertyNames.StartTime] = "2026-11-05T09:00:00Z",
                [MeetingPropertyNames.EndTime] = "2026-11-05T09:30:00Z",
                [MeetingPropertyNames.Title] = "Økonomitjek med Finobo",
                [MeetingPropertyNames.Outcome] = "SCHEDULED",
                [MeetingPropertyNames.ActivityType] = "Møde",
            },
            meeting.Properties);
    }

    [Theory]
    [InlineData(MeetingBookingOutcome.AlreadyBooked, EventId)]
    [InlineData(MeetingBookingOutcome.Booked, null)]
    public void A_booking_this_request_did_not_make_or_without_an_event_carries_no_meeting_and_no_booking_time(
        MeetingBookingOutcome outcome,
        string? calendarEventId)
    {
        var write = SelfBookingWrite.From("anna@example.dk", Booking(outcome, calendarEventId), Now);

        Assert.Null(write.Meeting);
        Assert.DoesNotContain(ContactPropertyNames.SelfBookedAt, write.Properties.Keys);
    }

    private static MeetingBooking Booking(MeetingBookingOutcome outcome, string? calendarEventId) =>
        new(outcome, new MeetingSlot(StartsAt, StartsAt.AddMinutes(30)), Consultant, calendarEventId);
}

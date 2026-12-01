using System.Globalization;
using FinoboPlatform.Core.Modules.Meetings;

namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>A booking as a contact write: Diamant and the self-booking conversion point, and the meeting, its consultant and the booking time where this request booked it.</summary>
internal static class SelfBookingWrite
{
    // Prod's workflows match on this text, so it is never renamed.
    private const string SelfBookingConversionPoint = "Diamant: Selvbook";

    // Without the customer's name, which the contact already holds.
    private const string MeetingTitle = "Økonomitjek med Finobo";

    private const string ScheduledOutcome = "SCHEDULED";

    // The portal's own value, the one its self-booked meetings carry, rather than one of HubSpot's defaults.
    private const string MeetingActivityType = "Møde";

    /// <summary>The write of <paramref name="booking"/> to the contact found by <paramref name="email"/>, booked at <paramref name="bookedAt"/>.</summary>
    internal static ContactWrite From(string email, MeetingBooking booking, DateTimeOffset bookedAt)
    {
        var properties = new ContactProperties();
        var meeting = Meeting(booking);

        properties.Set(ContactPropertyNames.LeadType, ContactWrite.DiamondLeadType);
        properties.Set(ContactPropertyNames.ConversionPoint, SelfBookingConversionPoint);

        // The portal's self-booking workflows start when this changes, so only a write that logs a new meeting sets it.
        if (meeting is not null)
        {
            properties.Set(ContactPropertyNames.SelfBookedAt, bookedAt.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture));
        }

        return ContactWrite.For(email, properties) with { Meeting = meeting };
    }

    // Logged by the request that booked it only; an already booked answer carries no event to upsert on.
    private static MeetingWrite? Meeting(MeetingBooking booking) =>
        booking is { Outcome: MeetingBookingOutcome.Booked, CalendarEventId: { } eventId }
            ? new MeetingWrite(eventId, new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [MeetingPropertyNames.Timestamp] = Utc(booking.Slot.StartsAt),
                [MeetingPropertyNames.StartTime] = Utc(booking.Slot.StartsAt),
                [MeetingPropertyNames.EndTime] = Utc(booking.Slot.EndsAt),
                [MeetingPropertyNames.Title] = MeetingTitle,
                [MeetingPropertyNames.Outcome] = ScheduledOutcome,
                [MeetingPropertyNames.ActivityType] = MeetingActivityType,
            }, booking.Consultant?.Id)
            : null;

    private static string Utc(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}

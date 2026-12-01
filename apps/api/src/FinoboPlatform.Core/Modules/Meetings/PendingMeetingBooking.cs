namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>A booking attempt as it is recorded before the scheduler is asked.</summary>
/// <param name="EmailKey">The person's email under <see cref="MeetingEmailKey"/>, never the email itself.</param>
/// <param name="LeaseExpiresAt">Until when the attempt may still be running; a pending row past it is a crash.</param>
/// <param name="ExpiresAt">Until when the attempt is kept.</param>
public sealed record PendingMeetingBooking(
    Guid Id,
    string EmailKey,
    DateTimeOffset StartsAt,
    DateTimeOffset LeaseExpiresAt,
    DateTimeOffset ExpiresAt);

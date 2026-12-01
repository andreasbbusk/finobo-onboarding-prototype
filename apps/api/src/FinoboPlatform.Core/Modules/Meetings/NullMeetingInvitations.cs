using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>The invitations where no queue is configured: each is logged and dropped.</summary>
public sealed partial class NullMeetingInvitations(ILogger<NullMeetingInvitations> logger) : IMeetingInvitations
{
    /// <summary>Logs the booking's id and drops the invitation.</summary>
    public Task InviteAsync(CustomerInvitation invitation)
    {
        ArgumentNullException.ThrowIfNull(invitation);

        LogDropped(invitation.BookingId);

        return Task.CompletedTask;
    }

    [LoggerMessage(
        EventId = 93,
        Level = LogLevel.Information,
        Message = "No invitation queue is configured, so the customer of booking {BookingId} is not invited")]
    private partial void LogDropped(Guid bookingId);
}

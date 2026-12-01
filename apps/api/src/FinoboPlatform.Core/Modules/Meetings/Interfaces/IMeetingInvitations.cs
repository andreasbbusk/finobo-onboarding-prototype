namespace FinoboPlatform.Core.Modules.Meetings.Interfaces;

/// <summary>Puts a booked meeting's customer on its event, so Exchange sends them the invitation. See <c>docs/api/modules/meetings.md</c>.</summary>
public interface IMeetingInvitations
{
    /// <summary>Hands <paramref name="invitation"/> on to be sent later; never throws.</summary>
    Task InviteAsync(CustomerInvitation invitation);
}

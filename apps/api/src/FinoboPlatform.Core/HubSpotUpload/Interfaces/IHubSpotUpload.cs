using FinoboPlatform.Core.Modules.Meetings;

namespace FinoboPlatform.Core.HubSpotUpload.Interfaces;

/// <summary>Hands onboarding leads to the HubSpot upload, and never fails the caller's flow.</summary>
// No cancellation token: an aborted request must not cancel a lead it already submitted, and the
// upload bounds its own send.
public interface IHubSpotUpload
{
    /// <summary>The initial lead from the contact step, before the number is proved.</summary>
    Task SubmitLeadAsync(LeadSubmission lead);

    /// <summary>The number the contact proved by OTP.</summary>
    /// <param name="phone">Canonical E.164.</param>
    Task RecordVerifiedPhoneAsync(string email, string phone);

    /// <summary>The contact's answer to the economic check.</summary>
    Task RecordEconomicCheckAsync(string email, bool accepted);

    /// <summary>A calculation the contact ran on the way to the result.</summary>
    Task RecordCalculationAsync(CalculationSubmission calculation);

    /// <summary>A meeting the contact booked, or had booked already.</summary>
    /// <param name="bookingId">The booking attempt's id, which a write that is not queued reports, so the meeting can be found.</param>
    Task RecordSelfBookingAsync(string email, MeetingBooking booking, Guid bookingId);
}

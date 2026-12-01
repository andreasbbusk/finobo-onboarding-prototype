using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Meetings;

namespace FinoboPlatform.Core.HubSpotUpload;

/// <summary>The upload where none is registered: every lead is dropped.</summary>
public sealed class NullHubSpotUpload : IHubSpotUpload
{
    /// <summary>Drops the lead.</summary>
    public Task SubmitLeadAsync(LeadSubmission lead) => Task.CompletedTask;

    /// <summary>Drops the number.</summary>
    public Task RecordVerifiedPhoneAsync(string email, string phone) => Task.CompletedTask;

    /// <summary>Drops the answer.</summary>
    public Task RecordEconomicCheckAsync(string email, bool accepted) => Task.CompletedTask;

    /// <summary>Drops the calculation.</summary>
    public Task RecordCalculationAsync(CalculationSubmission calculation) => Task.CompletedTask;

    /// <summary>Drops the booking.</summary>
    public Task RecordSelfBookingAsync(string email, MeetingBooking booking, Guid bookingId) => Task.CompletedTask;
}

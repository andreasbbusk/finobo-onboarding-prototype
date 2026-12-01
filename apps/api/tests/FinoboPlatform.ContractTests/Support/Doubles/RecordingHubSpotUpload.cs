using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Meetings;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>The HubSpot upload port, keeping every write it was handed.</summary>
internal sealed class RecordingHubSpotUpload : IHubSpotUpload
{
    private readonly List<LeadSubmission> _leads = [];

    private readonly List<(string Email, string Phone)> _verifiedPhones = [];

    private readonly List<(string Email, bool Accepted)> _economicChecks = [];

    private readonly List<CalculationSubmission> _calculations = [];

    private readonly List<(string Email, MeetingBooking Booking)> _selfBookings = [];

    private readonly TaskCompletionSource _selfBooked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Every lead submitted, in order.</summary>
    internal IReadOnlyList<LeadSubmission> Leads => _leads;

    /// <summary>Every verified number recorded, with its email, in order.</summary>
    internal IReadOnlyList<(string Email, string Phone)> VerifiedPhones => _verifiedPhones;

    /// <summary>Every economic-check answer recorded, with its email, in order.</summary>
    internal IReadOnlyList<(string Email, bool Accepted)> EconomicChecks => _economicChecks;

    /// <summary>Every calculation recorded, in order.</summary>
    internal IReadOnlyList<CalculationSubmission> Calculations => _calculations;

    /// <summary>Every booking recorded, with the booker's email, in order.</summary>
    internal IReadOnlyList<(string Email, MeetingBooking Booking)> SelfBookings => _selfBookings;

    /// <summary>Completes once a booking is recorded, which the booking endpoint does after its answer.</summary>
    internal Task SelfBooked => _selfBooked.Task;

    /// <summary>What each booking's send waits for; done at once unless a test holds it.</summary>
    internal Task SelfBookingSend { get; init; } = Task.CompletedTask;

    /// <inheritdoc/>
    public Task SubmitLeadAsync(LeadSubmission lead)
    {
        _leads.Add(lead);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task RecordVerifiedPhoneAsync(string email, string phone)
    {
        _verifiedPhones.Add((email, phone));

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task RecordEconomicCheckAsync(string email, bool accepted)
    {
        _economicChecks.Add((email, accepted));

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task RecordCalculationAsync(CalculationSubmission calculation)
    {
        _calculations.Add(calculation);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task RecordSelfBookingAsync(string email, MeetingBooking booking, Guid bookingId)
    {
        _selfBookings.Add((email, booking));
        _selfBooked.TrySetResult();

        return SelfBookingSend;
    }
}

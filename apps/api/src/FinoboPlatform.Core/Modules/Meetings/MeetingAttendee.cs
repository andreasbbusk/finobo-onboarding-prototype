namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>Who books a meeting. The email identifies them, and the phone is the one their proof verified.</summary>
/// <param name="Phone">Canonical E.164, the number the invitation says the customer is called on.</param>
public sealed record MeetingAttendee(string FirstName, string LastName, string Email, string Phone, bool HasMarketingConsent);

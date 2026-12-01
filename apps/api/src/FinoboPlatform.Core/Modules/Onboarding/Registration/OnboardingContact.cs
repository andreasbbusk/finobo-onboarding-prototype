namespace FinoboPlatform.Core.Modules.Onboarding.Registration;

/// <summary>The person, and the consents collected with their details.</summary>
/// <param name="Email">Where the confirmation link goes.</param>
/// <param name="Phone">The number the OTP funnel proved. Never null here.</param>
/// <param name="Consents">At least one decision. PII never lands without one.</param>
public sealed record OnboardingContact(
    string FirstName,
    string LastName,
    string Email,
    string Phone,
    IReadOnlyList<OnboardingConsent> Consents);

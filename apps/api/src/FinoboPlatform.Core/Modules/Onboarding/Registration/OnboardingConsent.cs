namespace FinoboPlatform.Core.Modules.Onboarding.Registration;

/// <summary>One consent decision taken on the contact form.</summary>
/// <param name="ConsentType">The wire string, not the enum: a database check constraint owns the taxonomy.</param>
public sealed record OnboardingConsent(string ConsentType, bool Granted);

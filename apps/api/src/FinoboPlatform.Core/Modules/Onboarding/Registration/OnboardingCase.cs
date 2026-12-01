using FinoboPlatform.Core.Modules.Address.Enrichment;

namespace FinoboPlatform.Core.Modules.Onboarding.Registration;

/// <summary>A pre-account case: the property, what the caller wants and the loans on it.</summary>
/// <param name="Property">The address the caller confirmed, already enriched.</param>
/// <param name="Goals">What they want out of it. May be empty.</param>
/// <param name="Loans">The loans, in the order they were calculated. Never empty.</param>
public sealed record OnboardingCase(
    EnrichedProperty Property,
    IReadOnlyList<OnboardingGoal> Goals,
    IReadOnlyList<OnboardingLoan> Loans);

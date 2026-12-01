using FinoboPlatform.Core.Modules.Address.Enrichment;

namespace FinoboPlatform.Core.Modules.Onboarding.Registration;

/// <summary>Everything the wizard collected before the account existed.</summary>
/// <param name="Property">The address the caller confirmed, already enriched.</param>
/// <param name="Goals">What they want out of it. May be empty.</param>
/// <param name="Loans">Their current loans. Never empty — the contract requires one.</param>
/// <param name="Contact">Who they are, and the consents they gave.</param>
/// <param name="InviteToken">A live household invite token, or <see langword="null"/> on an ordinary signup.</param>
/// <param name="Adults">The household's adults, the caller included. Unused on an invite, which already has a household.</param>
/// <param name="Children">The household's children. Unused on an invite.</param>
public sealed record AccountRegistration(
    EnrichedProperty Property,
    IReadOnlyList<OnboardingGoal> Goals,
    IReadOnlyList<OnboardingLoan> Loans,
    OnboardingContact Contact,
    string? InviteToken = null,
    int Adults = 1,
    int Children = 0);

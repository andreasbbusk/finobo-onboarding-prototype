using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Core.HubSpotUpload;

/// <summary>A calculation the contact ran before having an account: who they are, the case and what it came to.</summary>
public sealed record CalculationSubmission
{
    /// <summary>The address the contact step collected; HubSpot finds the contact by it.</summary>
    public required string Email { get; init; }

    /// <summary>The property the contact confirmed.</summary>
    public required EnrichedProperty Property { get; init; }

    /// <summary>What the calculation took the property to be worth, in kroner.</summary>
    public required decimal PropertyValue { get; init; }

    /// <summary>The loans the calculation was for, each with what it costs today, in the order the request gave them.</summary>
    public required IReadOnlyList<OnboardingLoan> Loans { get; init; }

    /// <summary>The figures the calculation answered with.</summary>
    public required RefinancingFigures Figures { get; init; }

    /// <summary>What the contact wants Finobo's help with, in the order the request gave them.</summary>
    public required IReadOnlyList<OnboardingGoal> Goals { get; init; }

    /// <summary>The adults in the contact's household, the contact included.</summary>
    public required int Adults { get; init; }

    /// <summary>The children in the contact's household.</summary>
    public required int Children { get; init; }

    /// <summary>The bank, fixed expenses and salaries the contact gave; each null where none was.</summary>
    public required HouseholdEconomy Economy { get; init; }
}

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Which privileged call the onboarding repository received.</summary>
internal enum OnboardingWrite
{
    /// <summary><c>start_onboarding_session</c>.</summary>
    Property,

    /// <summary><c>save_onboarding_goals</c>.</summary>
    Goals,

    /// <summary><c>save_onboarding_loans</c>.</summary>
    Loans,

    /// <summary><c>save_contact_with_consents</c>.</summary>
    Contact,

    /// <summary>The stamp that closes the onboarding write window.</summary>
    Completion,

    /// <summary>The delete of unclaimed cases past retention.</summary>
    UnclaimedCases,
}

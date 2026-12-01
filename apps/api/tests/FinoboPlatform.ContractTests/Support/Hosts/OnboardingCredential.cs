namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>What a request to an onboarding endpoint presents; public because a <c>[MemberData]</c> argument's type must be.</summary>
public enum OnboardingCredential
{
    /// <summary>Nothing: the endpoint is unguarded.</summary>
    None,

    /// <summary>A customer's bearer token.</summary>
    Session,

    /// <summary>The phone-verified proof cookie.</summary>
    PhoneVerifiedProof,
}

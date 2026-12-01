namespace FinoboPlatform.Core.Auth;

/// <summary>The messages auth answers with — guard refusals, and the person lookup's 500.</summary>
public static class AuthMessages
{
    /// <summary>Answered when the phone-verified proof cookie is missing or does not hold.</summary>
    public const string PhoneVerificationRequired = "Phone verification required";

    /// <summary>What the funnel shows someone who has an account but has never onboarded.</summary>
    public const string PersonNotFound = "Person not found - start an onboarding session first";

    /// <summary>
    /// 500 from the <c>platform.person</c> lookup the database refused. SQLSTATE is logged,
    /// not on the wire. Public because the directory in <c>Infrastructure</c> raises it.
    /// </summary>
    public const string PersonLookupFailed = "Failed to resolve person";
}

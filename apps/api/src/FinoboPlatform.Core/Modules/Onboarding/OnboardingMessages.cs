namespace FinoboPlatform.Core.Modules.Onboarding;

/// <summary>
/// What the onboarding module's failures reach the client with, 500s included because
/// <c>InternalErrorException</c> carries its message into the envelope. Public because the
/// repository in <c>Infrastructure</c> raises the persistence failure.
/// </summary>
public static class OnboardingMessages
{
    /// <summary>500 from the contact write or the abandoned signup's delete.</summary>
    public const string CreateAccountFailed = "Failed to create onboarding account";

    /// <summary>500 from the property, goal or loan write, on the calculation step and at create-account.</summary>
    public const string CaseWriteFailed = "Failed to store the onboarding case";

    /// <summary>400: the invite token was sent, but it is empty or only whitespace.</summary>
    public const string InviteTokenInvalid = "This invite link is not valid";

    /// <summary>400: signup without an invite token, and the address is already on a person row.</summary>
    public const string EmailAlreadyInUse = "The email address is already in use";

    /// <summary>500: the account exists but no person row could be resolved for it.</summary>
    public const string PersonResolveFailed = "Failed to resolve person after account creation";

    /// <summary>404: <c>save_contact_with_consents</c> raised <c>P0002</c>.</summary>
    public const string PersonNotFoundAfterRegistration = "Person not found after registration";

    /// <summary>500: persistence succeeded and the registration could not be closed off.</summary>
    public const string RegistrationCompletionFailed = "Failed to complete the registration";

    /// <summary>400: the proof cookie's number is not the one in the contact block.</summary>
    public const string PhoneProofMismatch = "Phone verification does not match contact";

    /// <summary>500 from <c>GET /onboarding/result</c>.</summary>
    public const string RecallFailed = "Failed to fetch the onboarding result";

    /// <summary>500 from <c>GET /onboarding/banks</c>: the stored list could not be read.</summary>
    public const string BanksReadFailed = "Failed to fetch the bank list";

    /// <summary>The database-failure fence's message for a failed store of the list, which the refresh catches.</summary>
    public const string BanksStoreFailed = "Failed to store the bank list";

    /// <summary>503 from <c>GET /onboarding/banks</c> only: no list is stored and none could be fetched.</summary>
    public const string BanksUnavailable = "The bank list is not available yet";
}

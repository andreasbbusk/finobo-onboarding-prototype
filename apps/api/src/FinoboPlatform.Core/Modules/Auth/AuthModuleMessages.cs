namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>The auth module's refusals once a credential is accepted; <see cref="FinoboPlatform.Core.Auth.AuthMessages"/> is the credential-check set.</summary>
public static class AuthModuleMessages
{
    /// <summary>Every credential failure on <c>POST /auth/login</c>, generic so the endpoint is no enumeration oracle.</summary>
    public const string InvalidCredentials = "Invalid email or password";

    /// <summary>A registration the provider refused as a client error.</summary>
    public const string SignUpFailed = "Sign up failed";

    /// <summary>409: the address already has an account. Sign-up discloses this by design.</summary>
    public const string AccountAlreadyExists = "An account with this email already exists";

    /// <summary>Every refusal of the confirm and resend steps, so neither can be asked which.</summary>
    public const string InvalidSignUpCode = "Invalid or expired code";

    /// <summary>Every refusal of <c>POST /auth/signup/invite</c>, so the route cannot be asked which.</summary>
    public const string InviteSignUpRefused = "Invalid or expired invite";

    /// <summary>There is no person row to open a registration for.</summary>
    public const string NoPersonToRegister = "No person to register";

    /// <summary>500: the provider finished the registration and issued nothing readable.</summary>
    public const string SignUpIssuedNoSession = "Registration completed without a session";

    /// <summary>A read or write against the registration flow table was refused by the database.</summary>
    public const string SignUpStoreFailed = "Failed to record the registration";

    /// <summary>The issue raised when the compensating delete fails, leaving the address blocked.</summary>
    public const string RollbackFailed =
        "Registration: failed to delete the account after a failed registration";

    /// <summary>The issue raised when a rolled-back account left its person row attached.</summary>
    public const string DetachFailed =
        "Registration rollback: the person row is still linked to a deleted account";

    /// <summary>The issue raised when a stranded registration's address lookup is refused.</summary>
    public const string AbandonLookupFailed =
        "Registration: failed to look the account up by address after a failed registration";

    /// <summary>The issue raised when a plain signup's household could not be provisioned; the registration still opens.</summary>
    public const string HouseholdFailed =
        "Registration: failed to provision the household, and the customer still receives the code";

    /// <summary>The issue raised when a finished registration's account could not be named; the registration stands.</summary>
    public const string NamingFailed =
        "Registration: failed to write the customer's name onto the new account";

    /// <summary>The issue raised when an abandoned registration's flow could not be spent.</summary>
    public const string AbandonFailed =
        "Registration: failed to spend the flow of an abandoned registration";

    /// <summary>Every refusal of <c>POST /auth/forgot-password/confirm</c>, so it cannot be asked which.</summary>
    public const string InvalidPasswordResetCode = "Invalid or expired code";

    /// <summary>A read or write against the password-reset flow table was refused by the database.</summary>
    public const string PasswordResetStoreFailed = "Failed to record the password reset";

    /// <summary>A refresh token the provider would not exchange.</summary>
    public const string InvalidSession = "Invalid or expired session";

    /// <summary>The provider would not revoke the caller's sessions.</summary>
    public const string SignOutAllFailed = "Failed to sign out";

    /// <summary>The requested address belongs to another account.</summary>
    public const string EmailInUse = "Email is already in use";

    /// <summary>The address asked for is the one the account already holds.</summary>
    public const string EmailUnchanged = "That is already your email address";

    /// <summary>Every refusal of an email- or phone-change confirm step, so none can be asked which case it was.</summary>
    public const string InvalidContactChangeCode = "Invalid or expired code";

    /// <summary>The account has no person row.</summary>
    public const string NoPersonToChangeEmailFor = "No person on this account to change the email for";

    /// <summary>The database refused an email-change flow read or write.</summary>
    public const string EmailChangeStoreFailed = "Failed to record the email change";

    /// <summary>The directory refused the revoke; nothing changed.</summary>
    public const string UpdatePasswordFailed = "Failed to update password";

    /// <summary>The account carries no address to sign back in with.</summary>
    public const string NoEmailToReauthenticate = "No email on account to sign in with";

    /// <summary>The password changed and the caller was left with no session.</summary>
    public const string PasswordChangedWithoutSession = "Password updated - sign in again";

    /// <summary>The sessions were revoked and the password was not replaced.</summary>
    public const string SessionsEndedPasswordUnchanged =
        "Sign in again with your current password - it was not changed";

    /// <summary>The 502 message when the provider did not take the code mail.</summary>
    public const string EmailChangeSendFailed = "Failed to send the email";

    /// <summary>The number asked for is the one the account already holds.</summary>
    public const string PhoneUnchanged = "That is already your phone number";

    /// <summary>The account has no person row.</summary>
    public const string NoPersonToChangePhoneFor = "No person on this account to change the phone number for";

    /// <summary>The database refused a phone-change flow read or write.</summary>
    public const string PhoneChangeStoreFailed = "Failed to record the phone change";

    /// <summary>The 502 message when the provider did not take the code SMS.</summary>
    public const string PhoneChangeSendFailed = "Failed to send the SMS";

    /// <summary>The phone-change SMS body, in Danish, with the code and how many minutes it stays valid.</summary>
    public static string PhoneChangeCode(string code) =>
        $"Din Finobo kode er {code}. Den udløber om {ContactChangePolicy.CodeTtlMinutes} minutter.";
}

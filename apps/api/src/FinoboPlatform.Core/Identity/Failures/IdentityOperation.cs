namespace FinoboPlatform.Core.Identity.Failures;

/// <summary>The identity-provider calls whose failures are classified before the caller maps them.</summary>
public enum IdentityOperation
{
    /// <summary>The native-authentication password grant behind <c>/auth/login</c>.</summary>
    SignIn,

    /// <summary>The native-authentication refresh grant behind <c>/auth/refresh</c>.</summary>
    Refresh,

    /// <summary>The directory call behind <c>/auth/signout/all</c> and the password change and reset.</summary>
    RevokeSessions,

    /// <summary>The directory write that sets an account's password.</summary>
    SetPassword,

    /// <summary>The directory write that moves an account onto a new sign-in address.</summary>
    SetEmail,

    /// <summary>The native-authentication call that opens a registration.</summary>
    StartRegistration,

    /// <summary>The native-authentication call that re-mails a pending registration code.</summary>
    ResendRegistrationCode,

    /// <summary>The native-authentication calls that finish a registration.</summary>
    CompleteRegistration,

    /// <summary>The native-authentication calls that open a password reset.</summary>
    StartPasswordReset,

    /// <summary>The native-authentication call that presents a password reset's mailed code.</summary>
    RedeemPasswordResetCode,

    /// <summary>The native-authentication calls that write a reset's new password.</summary>
    SubmitPasswordReset,
}

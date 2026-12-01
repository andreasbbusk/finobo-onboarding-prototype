namespace FinoboPlatform.Core.Identity.Failures;

/// <summary>The wire spelling of each <see cref="IdentityOperation"/>; renaming one changes a 502 body.</summary>
public static class IdentityOperations
{
    /// <summary>The spelling that reaches a client in a 502 message.</summary>
    public static string WireValue(this IdentityOperation operation) => operation switch
    {
        IdentityOperation.SignIn => "sign-in",
        IdentityOperation.Refresh => "refresh",
        IdentityOperation.RevokeSessions => "revoke-sessions",
        IdentityOperation.SetPassword => "set-password",
        IdentityOperation.SetEmail => "set-email",
        IdentityOperation.StartRegistration => "start-registration",
        IdentityOperation.ResendRegistrationCode => "resend-registration-code",
        IdentityOperation.CompleteRegistration => "complete-registration",
        IdentityOperation.StartPasswordReset => "start-password-reset",
        IdentityOperation.RedeemPasswordResetCode => "redeem-password-reset-code",
        IdentityOperation.SubmitPasswordReset => "submit-password-reset",
        _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, "Unmapped identity operation."),
    };
}

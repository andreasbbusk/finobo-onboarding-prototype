namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>Which registration an open flow belongs to; each is refused at the other's confirm.</summary>
public enum SignUpFlowKind
{
    /// <summary>Opened at <c>POST /auth/signup</c> and confirmed at <c>POST /auth/signup/confirm</c>.</summary>
    SignUp,

    /// <summary>Opened at <c>POST /auth/signup/invite</c> and confirmed at <c>POST /auth/signup/confirm</c> while its invite is live.</summary>
    InviteSignUp,

    /// <summary>Opened at <c>POST /onboarding/create-account</c> and confirmed at <c>POST /onboarding/confirm-account</c>.</summary>
    OnboardingSignUp,
}

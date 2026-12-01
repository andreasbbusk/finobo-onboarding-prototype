namespace FinoboPlatform.Api.Modules.Auth;

/// <summary>
/// The paths, the tag and the operation ids this module publishes. An operation id names
/// the client's route constant — renaming one renames a constant <c>apps/web</c> imports.
/// </summary>
internal static class AuthRoutes
{
    /// <summary>The module's route prefix.</summary>
    internal const string Auth = "/auth";

    /// <summary>The OpenAPI tag every route here carries.</summary>
    internal const string Tag = "auth";

    /// <summary>Email and password, exchanged for a session.</summary>
    internal const string Login = "/login";

    /// <summary>Registration of a new account.</summary>
    internal const string SignUp = "/signup";

    /// <summary>Registration of the person an invite names.</summary>
    internal const string SignUpWithInvite = "/signup/invite";

    /// <summary>Redemption of the code that registration mailed.</summary>
    internal const string SignUpConfirm = "/signup/confirm";

    /// <summary>A password reset, opened for whoever cannot sign in.</summary>
    internal const string ForgotPassword = "/forgot-password";

    /// <summary>Redemption of the code that reset mailed, and the new password.</summary>
    internal const string ForgotPasswordConfirm = "/forgot-password/confirm";

    /// <summary>A refresh token, exchanged for a fresh session.</summary>
    internal const string Refresh = "/refresh";

    /// <summary>The caller's own account.</summary>
    internal const string Me = "/me";

    /// <summary>Revocation of every session the caller's account holds, on every device.</summary>
    internal const string SignOutAll = "/signout/all";

    /// <summary>A change of the caller's email address.</summary>
    internal const string Email = "/email";

    /// <summary>Redemption of the code that change mailed to the current address.</summary>
    internal const string EmailConfirmCurrent = "/email/confirm-current";

    /// <summary>Redemption of the code that change mailed to the new address.</summary>
    internal const string EmailConfirm = "/email/confirm";

    /// <summary>A change of the caller's phone number.</summary>
    internal const string Phone = "/phone";

    /// <summary>Redemption of the code that change texted to the new number.</summary>
    internal const string PhoneConfirm = "/phone/confirm";

    /// <summary>A change of the caller's password.</summary>
    internal const string Password = "/password";

    /// <summary>A re-sent registration code.</summary>
    internal const string VerifyEmail = "/verify-email";

    /// <summary>Operation id for <c>POST /auth/login</c>.</summary>
    internal const string LoginOperation = "login";

    /// <summary>Operation id for <c>POST /auth/signup</c>.</summary>
    internal const string SignUpOperation = "signup";

    /// <summary>Operation id for <c>POST /auth/signup/invite</c>.</summary>
    internal const string SignUpWithInviteOperation = "signupWithInvite";

    /// <summary>Operation id for <c>POST /auth/signup/confirm</c>.</summary>
    internal const string ConfirmSignUpOperation = "confirmSignUp";

    /// <summary>Operation id for <c>POST /auth/forgot-password</c>.</summary>
    internal const string ForgotPasswordOperation = "forgotPassword";

    /// <summary>Operation id for <c>POST /auth/forgot-password/confirm</c>.</summary>
    internal const string ConfirmPasswordResetOperation = "confirmPasswordReset";

    /// <summary>Operation id for <c>POST /auth/refresh</c>.</summary>
    internal const string RefreshOperation = "refresh";

    /// <summary>Operation id for <c>GET /auth/me</c>.</summary>
    internal const string MeOperation = "me";

    /// <summary>Operation id for <c>POST /auth/signout/all</c>.</summary>
    internal const string SignOutAllOperation = "signOutAll";

    /// <summary>Operation id for <c>PATCH /auth/email</c>.</summary>
    internal const string UpdateEmailOperation = "updateEmail";

    /// <summary>Operation id for <c>POST /auth/email/confirm-current</c>.</summary>
    internal const string ConfirmCurrentEmailOperation = "confirmCurrentEmail";

    /// <summary>Operation id for <c>POST /auth/email/confirm</c>.</summary>
    internal const string ConfirmEmailChangeOperation = "confirmEmailChange";

    /// <summary>Operation id for <c>PATCH /auth/phone</c>.</summary>
    internal const string UpdatePhoneOperation = "updatePhone";

    /// <summary>Operation id for <c>POST /auth/phone/confirm</c>.</summary>
    internal const string ConfirmPhoneChangeOperation = "confirmPhoneChange";

    /// <summary>Operation id for <c>PATCH /auth/password</c>.</summary>
    internal const string UpdatePasswordOperation = "updatePassword";

    /// <summary>Operation id for <c>POST /auth/verify-email</c>.</summary>
    internal const string VerifyEmailOperation = "verifyEmail";
}

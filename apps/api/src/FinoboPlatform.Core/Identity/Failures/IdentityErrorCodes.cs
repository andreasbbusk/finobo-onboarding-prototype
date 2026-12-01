namespace FinoboPlatform.Core.Identity.Failures;

/// <summary>The provider error codes this platform reads or writes by name.</summary>
public static class IdentityErrorCodes
{
    /// <summary>Every client-side sign-in refusal, whatever the provider said.</summary>
    public const string InvalidCredentials = "invalid_credentials";

    /// <summary>A registration started for an address the provider already holds.</summary>
    public const string UserAlreadyExists = "user_already_exists";

    /// <summary>A registration's code step asking for a password as well (D145).</summary>
    public const string CredentialRequired = "credential_required";
}

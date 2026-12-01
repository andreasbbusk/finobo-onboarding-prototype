namespace FinoboPlatform.Core.Auth;

/// <summary>The messages a failure to keep <c>platform.person</c> in step with its account ends in.</summary>
public static class PersonIdentityMessages
{
    /// <summary>A write against the account-to-person link was refused by the database.</summary>
    public const string ProvisioningFailed = "Failed to provision the person";

    /// <summary>The row named does not exist, or already belongs to another account.</summary>
    public const string PersonNotLinkable = "This person cannot be linked to an account";

    /// <summary>Writing the account's contact details onto its person row was refused.</summary>
    public const string MirrorFailed = "Failed to update the person's contact details";

    /// <summary>Writing the account's revocation floor onto its person row was refused.</summary>
    public const string RevocationFloorFailed = "Failed to revoke the account's sessions";
}

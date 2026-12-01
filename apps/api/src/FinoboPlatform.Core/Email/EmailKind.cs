namespace FinoboPlatform.Core.Email;

/// <summary>The kind of mail, which picks the address it is sent from; each host maps a kind to an address.</summary>
public enum EmailKind
{
    /// <summary>Mail about the customer's own account, such as a one-time code.</summary>
    Account,
}

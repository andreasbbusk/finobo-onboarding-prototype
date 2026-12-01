namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>What confirming a charged phone change did.</summary>
public enum PhoneChangeConfirmation
{
    /// <summary>The flow was spent and the account now holds the number, confirmed.</summary>
    Written,

    /// <summary>A restart or another confirm spent the flow first, so nothing was written.</summary>
    FlowGone,

    /// <summary>The account has no person row to write the number to.</summary>
    NoPerson,
}

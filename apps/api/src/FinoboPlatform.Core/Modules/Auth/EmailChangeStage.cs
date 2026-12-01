namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>Which address an open email change is proving; a code is redeemed only at its own stage's step.</summary>
public enum EmailChangeStage
{
    /// <summary>The code went to the address the account holds, for <c>POST /auth/email/confirm-current</c>.</summary>
    CurrentAddress,

    /// <summary>The code went to the new address, for <c>POST /auth/email/confirm</c>.</summary>
    NewAddress,
}

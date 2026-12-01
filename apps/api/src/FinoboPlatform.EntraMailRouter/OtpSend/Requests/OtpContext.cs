namespace FinoboPlatform.EntraMailRouter.OtpSend.Requests;

/// <summary>The address and code to mail. Neither may reach a log line.</summary>
internal sealed class OtpContext
{
    /// <summary>The recipient's email address.</summary>
    public string? Identifier { get; init; }

    /// <summary>The one-time code. Bound case-insensitively, as Microsoft's samples spell it <c>onetimecode</c>.</summary>
    public string? OneTimeCode { get; init; }
}

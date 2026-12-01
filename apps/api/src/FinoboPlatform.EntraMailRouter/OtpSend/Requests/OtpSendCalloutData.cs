namespace FinoboPlatform.EntraMailRouter.OtpSend.Requests;

/// <summary>The <c>onOtpSendCalloutData</c> object; only the members this router reads are declared.</summary>
internal sealed class OtpSendCalloutData
{
    /// <summary>The tenant the event happened in.</summary>
    public string? TenantId { get; init; }

    /// <summary>The listener that matched the event.</summary>
    public string? AuthenticationEventListenerId { get; init; }

    /// <summary>The custom authentication extension that called.</summary>
    public string? CustomAuthenticationExtensionId { get; init; }

    /// <summary>Where the sign-in came from.</summary>
    public CalloutAuthenticationContext? AuthenticationContext { get; init; }

    /// <summary>The address and the code to send.</summary>
    public OtpContext? OtpContext { get; init; }
}

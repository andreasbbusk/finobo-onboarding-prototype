namespace FinoboPlatform.EntraMailRouter.OtpSend.Requests;

/// <summary>The body Entra posts for an <c>emailOtpSend</c> event.</summary>
// Classes, not records: a record's ToString prints every member, the address and code included.
internal sealed class OtpSendRequest
{
    /// <summary>The callout data.</summary>
    public OtpSendCalloutData? Data { get; init; }
}

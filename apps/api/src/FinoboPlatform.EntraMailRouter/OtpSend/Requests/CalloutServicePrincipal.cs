namespace FinoboPlatform.EntraMailRouter.OtpSend.Requests;

/// <summary>A service principal the callout names; only its app id is read.</summary>
internal sealed class CalloutServicePrincipal
{
    /// <summary>The application's client id.</summary>
    public string? AppId { get; init; }
}

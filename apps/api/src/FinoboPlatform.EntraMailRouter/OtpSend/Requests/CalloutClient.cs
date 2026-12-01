namespace FinoboPlatform.EntraMailRouter.OtpSend.Requests;

/// <summary>The callout's <c>client</c>, less <c>ip</c>.</summary>
internal sealed class CalloutClient
{
    /// <summary>The user's locale, such as <c>en-us</c>.</summary>
    public string? Locale { get; init; }

    /// <summary>The user's market, such as <c>en-us</c>.</summary>
    public string? Market { get; init; }
}

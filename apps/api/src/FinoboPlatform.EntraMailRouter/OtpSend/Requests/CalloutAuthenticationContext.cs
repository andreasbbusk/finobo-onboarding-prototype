namespace FinoboPlatform.EntraMailRouter.OtpSend.Requests;

/// <summary>The callout's <c>authenticationContext</c>, less the client IP, which is personal data.</summary>
internal sealed class CalloutAuthenticationContext
{
    /// <summary>The id that ties the callout to the tenant's sign-in log.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Why the code is being sent, such as <c>signUp</c>.</summary>
    public string? RequestType { get; init; }

    /// <summary>The user's locale and market.</summary>
    public CalloutClient? Client { get; init; }

    /// <summary>The application the user is signing in to.</summary>
    public CalloutServicePrincipal? ClientServicePrincipal { get; init; }
}

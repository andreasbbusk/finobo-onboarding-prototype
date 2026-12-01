namespace FinoboPlatform.EntraMailRouter.Authentication;

/// <summary>Microsoft's Authentication Events service, the one caller this router serves.</summary>
internal static class AuthenticationEventsCaller
{
    /// <summary>The bearer scheme a callout authenticates with.</summary>
    internal const string Scheme = "AuthenticationEvents";

    /// <summary>The policy that admits a callout from the service and nothing else.</summary>
    internal const string Policy = "AuthenticationEventsService";

    /// <summary>The service's app id, which its token carries as <c>azp</c> (v2) or <c>appid</c> (v1).</summary>
    internal const string ServiceAppId = "99045fe1-7639-4a75-9d4a-577b6ca3810f";

    /// <summary>The v2 claim naming the app that obtained the token.</summary>
    internal const string AuthorizedPartyClaim = "azp";

    /// <summary>The v1 claim naming the app that obtained the token.</summary>
    internal const string AppIdClaim = "appid";
}

namespace FinoboPlatform.Core.Email;

/// <summary>The failure tokens a caller may see; they reach logs and dashboards, so they are a wire contract.</summary>
public static class EmailFailureReasons
{
    /// <summary>The request exceeded the client's deadline.</summary>
    public const string Timeout = "resend_timeout";

    /// <summary>The request never produced a response — DNS, connection, TLS.</summary>
    public const string RequestFailed = "resend_request_failed";

    /// <summary>The provider answered, and refused.</summary>
    public const string HttpError = "resend_http_error";

    /// <summary>No provider credentials, in an environment that will not fake a send.</summary>
    public const string NotConfigured = "email_provider_not_configured";
}

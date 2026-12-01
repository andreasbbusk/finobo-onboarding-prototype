namespace FinoboPlatform.Core.Sms;

/// <summary>
/// The failure tokens a caller may see. They reach logs and dashboards, so they are a
/// wire contract of their own — a stalled provider and a dead one need different fixes.
/// </summary>
public static class SmsFailureReasons
{
    /// <summary>The request exceeded the client's deadline.</summary>
    public const string Timeout = "inmobile_timeout";

    /// <summary>The request never produced a response — DNS, connection, TLS.</summary>
    public const string RequestFailed = "inmobile_request_failed";

    /// <summary>The provider answered, and refused.</summary>
    public const string HttpError = "inmobile_http_error";

    /// <summary>No provider credentials, in an environment that will not fake a send.</summary>
    public const string NotConfigured = "sms_provider_not_configured";
}

using FinoboPlatform.Core;

namespace FinoboPlatform.Infrastructure.Sms;

/// <summary>Where inMobile is, what to present to it, how long to wait, and what to do with no credentials.</summary>
public sealed class InMobileOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "InMobile";

    /// <summary>The v4 outgoing-SMS endpoint, relative to <see cref="BaseAddress"/>.</summary>
    internal const string OutgoingPath = "v4/sms/outgoing";

    /// <summary>The API root. Overridable so a test can point the client at itself.</summary>
    public Uri BaseAddress { get; set; } = new("https://api.inmobile.com/");

    /// <summary>The api key, presented as the HTTP Basic <em>password</em>.</summary>
    public string? ApiKey { get; set; }

    /// <summary>The sender id every message is sent from.</summary>
    public string? Sender { get; set; }

    /// <summary>
    /// How long one send may take. Bounded so a stalled provider cannot pin the OTP
    /// request open while a user waits on the verification screen.
    /// </summary>
    public TimeSpan Timeout { get; set; } = Timeouts.InMobileSmsSend;

    /// <summary>
    /// With no credentials, whether to log the message and report it delivered rather than
    /// fail closed. The host decides, having the <c>IHostEnvironment</c> this layer lacks.
    /// </summary>
    public bool LogWhenUnconfigured { get; set; }

    /// <summary>
    /// Whether both credentials are present. One of two counts as none, so a deployment
    /// that set only one cannot quietly send from the wrong sender id.
    /// </summary>
    internal bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Sender);
}

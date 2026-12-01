using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.EntraMailRouter.Authentication;
using FinoboPlatform.EntraMailRouter.OtpSend.Requests;
using Microsoft.Extensions.Options;

namespace FinoboPlatform.EntraMailRouter.OtpSend;

/// <summary>Checks a callout, mails its code through Resend and tells Entra whether to continue.</summary>
internal sealed partial class OtpSendHandler
{
    /// <summary>The title of the Sentry issue raised when a code was not mailed.</summary>
    internal const string NotMailedIssueTitle = "A one-time code was not mailed";

    /// <summary>Entra's success body, verbatim: any other action count or type fails the sign-in.</summary>
    private const string ContinueWithDefaultBehavior =
        """{"data":{"@odata.type":"microsoft.graph.OnOtpSendResponseData","actions":[{"@odata.type":"microsoft.graph.OtpSend.continueWithDefaultBehavior"}]}}""";

    /// <summary>Exactly this; Entra fails the callout on any other content type.</summary>
    private const string JsonContentType = "application/json";

    private readonly Guid _tenantId;

    private readonly RecipientSendCap _cap;

    private readonly IEmailClient _email;

    private readonly IIssueReporter _issues;

    // A field rather than a captured primary-constructor parameter, because the LoggerMessage
    // source generator resolves the logger by looking for one.
    private readonly ILogger<OtpSendHandler> _logger;

    /// <summary>Reads the validated tenant once.</summary>
    public OtpSendHandler(
        IOptions<AuthenticationEventsOptions> options,
        RecipientSendCap cap,
        IEmailClient email,
        IIssueReporter issues,
        ILogger<OtpSendHandler> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        // Not null: reading Value runs the validator, which refuses a tenant id that is not a GUID.
        _tenantId = Guid.Parse(options.Value.TenantId!);
        _cap = cap;
        _email = email;
        _issues = issues;
        _logger = logger;
    }

    /// <summary>The answer to one callout.</summary>
    /// <returns>
    /// 200 with the continue body; 400 without an address, a code or a correlation id; 403 for another
    /// tenant's event; 503 over the recipient's cap; 502 when the mail was not sent.
    /// </returns>
    internal async Task<IResult> HandleAsync(OtpSendRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Data is not { } data)
        {
            LogIncompleteCallout();
            return TypedResults.BadRequest();
        }

        if (!Guid.TryParse(data.TenantId, out var tenantId) || tenantId != _tenantId)
        {
            LogForeignTenant();
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        }

        if (AcceptedCallout.From(data) is not { } callout)
        {
            LogIncompleteCallout();
            return TypedResults.BadRequest();
        }

        LogAccepted(data);
        return await MailAsync(callout);
    }

    private async Task<IResult> MailAsync(AcceptedCallout callout)
    {
        // Reserved before the send, so concurrent callouts cannot all pass the cap check at once.
        using var reservation = _cap.TryReserve(callout.EmailAddress);
        if (reservation is null)
        {
            LogOverCap();
            return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        // A send Entra stopped waiting for still finishes; Resend's timeout bounds it.
        var delivery = await _email.SendAsync(OtpMail.For(callout), CancellationToken.None);
        if (!delivery.Delivered)
        {
            ReportNotMailed(delivery);
            return TypedResults.StatusCode(StatusCodes.Status502BadGateway);
        }

        // Committed only once delivered. Disposed uncommitted, it frees the place, so a Resend outage that
        // Entra retries through spends none of the cap.
        reservation.Commit();
        return TypedResults.Text(ContinueWithDefaultBehavior, JsonContentType);
    }

    private void ReportNotMailed(EmailDelivery delivery)
    {
        LogNotMailed(delivery.Reason, delivery.ProviderStatus);
        _issues.CaptureError(
            NotMailedIssueTitle,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["reason"] = delivery.Reason,
                ["providerStatus"] = delivery.ProviderStatus,
            });
    }

    private void LogAccepted(OtpSendCalloutData data)
    {
        var context = data.AuthenticationContext;

        LogOtpSendCallout(
            context?.RequestType,
            context?.Client?.Locale,
            context?.Client?.Market,
            context?.CorrelationId,
            data.AuthenticationEventListenerId,
            data.CustomAuthenticationExtensionId,
            context?.ClientServicePrincipal?.AppId);
    }

    // Never the address or the code: these lines are kept in Log Analytics as written, unredacted.
    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Information,
        Message = "otp send callout {RequestType} {Locale} {Market} {CorrelationId} {AuthenticationEventListenerId} {CustomAuthenticationExtensionId} {ClientAppId}")]
    private partial void LogOtpSendCallout(
        string? requestType,
        string? locale,
        string? market,
        string? correlationId,
        string? authenticationEventListenerId,
        string? customAuthenticationExtensionId,
        string? clientAppId);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "otp send callout refused: another tenant's event")]
    private partial void LogForeignTenant();

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "otp send callout refused: no address, code or correlation id")]
    private partial void LogIncompleteCallout();

    // Warning level and no Sentry issue: someone asking too often is expected abuse.
    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "otp send callout refused: the recipient is over its send cap")]
    private partial void LogOverCap();

    [LoggerMessage(EventId = 5, Level = LogLevel.Error, Message = "otp send callout failed: the mail was not sent {Reason} {ProviderStatus}")]
    private partial void LogNotMailed(string? reason, int? providerStatus);
}

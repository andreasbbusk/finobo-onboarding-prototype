namespace FinoboPlatform.Core;

/// <summary>The value of every timeout in the API, the mail router and their libraries, so none is set anywhere else.</summary>
// Keep an onboarding call's timeouts, added up along its slowest path, under the web's 20 s wait for every call, so the
// customer gets the API's answer rather than the web giving up; docs/api/modules/meetings.md adds them up for the booking.
public static class Timeouts
{
    /// <summary>Fetching the database access token before the API serves its first request.</summary>
    public static TimeSpan DatabaseTokenAtStartup { get; } = TimeSpan.FromSeconds(20);

    /// <summary>One Graph read, its retries included: the slots' free/busy, the consultant list and a photo.</summary>
    public static TimeSpan GraphMeetingRead { get; } = TimeSpan.FromSeconds(8);

    /// <summary>One of a booking's Graph reads, its retries included: the recheck and the own-meeting lookup; under <see cref="GraphMeetingRead"/>, so the booking's Graph calls fit inside the web's wait.</summary>
    public static TimeSpan GraphMeetingBookingRead { get; } = TimeSpan.FromSeconds(6);

    /// <summary>Creating the meeting in the consultant's calendar, its retries included.</summary>
    public static TimeSpan GraphMeetingCreate { get; } = TimeSpan.FromSeconds(6);

    /// <summary>One native-authentication request to Entra.</summary>
    public static TimeSpan EntraNativeAuthentication { get; } = TimeSpan.FromSeconds(8);

    /// <summary>Polling a just-created account until the directory stops answering 404.</summary>
    public static TimeSpan EntraAccountConvergence { get; } = TimeSpan.FromSeconds(12);

    /// <summary>Polling a lookup until the directory's index lists the account.</summary>
    public static TimeSpan EntraAccountIndex { get; } = TimeSpan.FromSeconds(12);

    /// <summary>Writing a new account's name at registration; just over <see cref="EntraAccountConvergence"/>, so a just-created account is still named.</summary>
    public static TimeSpan EntraAccountNaming { get; } = TimeSpan.FromSeconds(15);

    /// <summary>Polling a password reset until Entra reports it done; just over <see cref="EntraAccountConvergence"/>.</summary>
    public static TimeSpan EntraPasswordResetCompletion { get; } = TimeSpan.FromSeconds(15);

    /// <summary>One Raadtilbolig search or rates attempt's wait for response headers; a property lookup has none.</summary>
    public static TimeSpan RaadtilboligAttempt { get; } = TimeSpan.FromSeconds(5);

    /// <summary>One Raadtilbolig call, its token fetch, retry and reading the body included; also the onboarding facts lookup's deadline.</summary>
    public static TimeSpan RaadtilboligTotal { get; } = TimeSpan.FromSeconds(10);

    /// <summary>The Cognito token call in front of Raadtilbolig.</summary>
    public static TimeSpan RaadtilboligToken { get; } = TimeSpan.FromSeconds(5);

    /// <summary>A refinancing calculation's wait for Raadtilbolig's rate quote before the configured rate applies.</summary>
    public static TimeSpan RaadtilboligRates { get; } = TimeSpan.FromSeconds(3);

    /// <summary>One retryable HubSpot attempt's wait for response headers.</summary>
    public static TimeSpan HubSpotAttempt { get; } = TimeSpan.FromSeconds(5);

    /// <summary>One HubSpot call, its retry, the portal check and reading the body included.</summary>
    public static TimeSpan HubSpotTotal { get; } = TimeSpan.FromSeconds(15);

    /// <summary>Reading the bank list from HubSpot.</summary>
    public static TimeSpan HubSpotBankListRead { get; } = TimeSpan.FromSeconds(3);

    /// <summary>Queueing one HubSpot contact write on Service Bus.</summary>
    public static TimeSpan HubSpotUploadSend { get; } = TimeSpan.FromSeconds(5);

    /// <summary>How long the upload processor waits on an idle contact's session before it takes another.</summary>
    public static TimeSpan HubSpotUploadSessionIdle { get; } = TimeSpan.FromSeconds(10);

    /// <summary>Queueing one meeting invitation on Service Bus.</summary>
    public static TimeSpan MeetingInvitationSend { get; } = TimeSpan.FromSeconds(5);

    /// <summary>One Resend email send from the API.</summary>
    public static TimeSpan ResendEmailSend { get; } = TimeSpan.FromSeconds(8);

    /// <summary>One Resend send from the Entra mail router, inside Entra's 2 s callout timeout so the router answers first.</summary>
    public static TimeSpan EntraMailRouterResendSend { get; } = TimeSpan.FromMilliseconds(1500);

    /// <summary>One inMobile SMS send.</summary>
    public static TimeSpan InMobileSmsSend { get; } = TimeSpan.FromSeconds(8);

    /// <summary>One redaction pattern's match, against a pattern that backtracks without end.</summary>
    public static TimeSpan PiiRedactionMatch { get; } = TimeSpan.FromSeconds(1);
}

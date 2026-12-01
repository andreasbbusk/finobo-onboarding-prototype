using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Sms;
using FinoboPlatform.Core.Sms.Interfaces;
using FinoboPlatform.Infrastructure.Http;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Sms;

/// <summary>
/// inMobile's v4 outgoing-SMS endpoint. Every failure leaves as an <see cref="SmsDelivery"/> reason and
/// is logged here, where the status is known and the recipient and code are not.
/// </summary>
internal sealed partial class InMobileSmsClient : ISmsClient
{
    // The provider ignores the username half of the Basic credential; only the password
    // is read, and Bearer answers 401.
    private const string IgnoredUser = "_";

    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;

    private readonly string _sender;

    // A field rather than a captured primary-constructor parameter, because the
    // LoggerMessage source generator resolves the logger by looking for one.
    private readonly ILogger<InMobileSmsClient> _logger;

    /// <summary>Creates the client for one sender id.</summary>
    internal InMobileSmsClient(HttpClient http, string sender, ILogger<InMobileSmsClient> logger)
    {
        _http = http;
        _sender = sender;
        _logger = logger;
    }

    /// <summary>Sends one message, and logs any failure.</summary>
    public async Task<SmsDelivery> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var delivery = await AttemptAsync(message, cancellationToken);
        if (!delivery.Delivered)
        {
            LogSendFailed(delivery.Reason, delivery.ProviderStatus);
        }

        return delivery;
    }

    /// <summary>The Basic credential inMobile expects: an ignored user, the key as password.</summary>
    internal static string BasicCredential(string apiKey) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{IgnoredUser}:{apiKey}"));

    /// <summary>The msisdn form of a canonical E.164 number — the provider takes no <c>+</c>.</summary>
    private static string Msisdn(string phone) => phone.TrimStart('+');

    /// <summary>Makes the call, and never throws for a delivery failure.</summary>
    /// <returns>The delivery, or a failure carrying the reason it was classified as.</returns>
    private async Task<SmsDelivery> AttemptAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        try
        {
            return await PostAsync(message, cancellationToken);
        }
        catch (Exception failure) when (TransientHttpFailure.IsTransient(failure, cancellationToken))
        {
            return SmsDelivery.Failed(
                TransientHttpFailure.IsTimeout(failure)
                    ? SmsFailureReasons.Timeout
                    : SmsFailureReasons.RequestFailed);
        }
    }

    private async Task<SmsDelivery> PostAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        using var content = JsonContent.Create(Payload(message), options: PayloadOptions);
        using var response = await _http
            .PostAsync(InMobileOptions.OutgoingPath, content, cancellationToken);

        return response.IsSuccessStatusCode
            ? SmsDelivery.Sent
            : SmsDelivery.Failed(SmsFailureReasons.HttpError, (int)response.StatusCode);
    }

    private OutgoingSms Payload(SmsMessage message) =>
        new([new OutgoingMessage(Msisdn(message.To), _sender, message.Body)]);

    // Reason and status only: recipient and body are personal data, and the body carries the code. A
    // test pins the omission.
    [LoggerMessage(
        EventId = 21,
        Level = LogLevel.Error,
        Message = "inMobile refused an SMS {Reason} {ProviderStatus}")]
    private partial void LogSendFailed(string? reason, int? providerStatus);

    // A `messages` array and not a flat { to, from, text }: the endpoint declares
    // additionalProperties: false and refuses the flat shape with a 400.
    private sealed record OutgoingSms(
        [property: JsonPropertyName("messages")] IReadOnlyList<OutgoingMessage> Messages);

    private sealed record OutgoingMessage(
        [property: JsonPropertyName("to")] string To,
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("text")] string Text);
}

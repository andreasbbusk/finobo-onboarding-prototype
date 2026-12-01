using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.Core.Sms;
using FinoboPlatform.Infrastructure.Sms;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.Sms;

/// <summary>
/// What the inMobile client sends and what it makes of the answer. A failed delivery has to be
/// reported, since the OTP endpoint answers it with a 500 rather than claim a code was sent.
/// </summary>
public sealed class InMobileSmsClientTests
{
    private const string TestPhone = "+4522334455";

    private const string TestBody = "Din Finobo kode er 123456.";

    private const string Msisdn = "4522334455";

    /// <summary>Bounds a send that should have hit its deadline, so a hang fails instead of stalling the suite.</summary>
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(5);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Posts_to_the_v4_outgoing_endpoint()
    {
        var handler = Accepting();
        await SendAsync(handler);

        Assert.Equal(
            new Uri("https://api.inmobile.com/v4/sms/outgoing"),
            Assert.Single(handler.Requests).Uri);
    }

    [Fact]
    public async Task Posts_rather_than_gets()
    {
        var handler = Accepting();
        await SendAsync(handler);

        Assert.Equal(HttpMethod.Post, Assert.Single(handler.Requests).Method);
    }

    [Fact]
    public async Task Authenticates_with_basic_where_the_api_key_is_the_password()
    {
        var handler = Accepting();
        await SendAsync(handler);

        var authorization = Assert.Single(handler.Requests).Authorization;
        Assert.StartsWith("Basic ", authorization, StringComparison.Ordinal);

        var decoded = Encoding.UTF8.GetString(
            Convert.FromBase64String(authorization!["Basic ".Length..]));
        Assert.Equal(SmsTestHost.ApiKey, decoded.Split(':')[1]);
    }

    [Fact]
    public async Task Wraps_the_message_in_a_messages_array()
    {
        var handler = Accepting();
        await SendAsync(handler);

        Assert.Equal(
            $$"""{"messages":[{"to":"{{Msisdn}}","from":"{{SmsTestHost.Sender}}","text":"{{TestBody}}"}]}""",
            Assert.Single(handler.Requests).Body);
    }

    [Fact]
    public async Task Sends_the_recipient_as_an_msisdn_stripping_the_e164_plus()
    {
        var handler = Accepting();
        await SendAsync(handler);

        Assert.Equal(Msisdn, Recipient(handler));
    }

    [Fact]
    public async Task A_stalled_provider_is_abandoned_rather_than_awaited()
    {
        var handler = new RecordingHttpHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return RecordingHttpHandler.Response(HttpStatusCode.OK, "{}");
        });

        var delivery = await SendAsync(handler, timeout: TimeSpan.FromMilliseconds(50))
            .WaitAsync(Guard, Cancellation);

        Assert.Equal(new SmsDelivery(false, SmsFailureReasons.Timeout), delivery);
    }

    // The stall comes after the headers, which only HttpClient.Timeout still covers.
    [Fact]
    public async Task A_provider_that_stalls_the_body_is_abandoned_as_a_timeout()
    {
        var delivery = await SendAsync(StallingTheBody(), timeout: TimeSpan.FromMilliseconds(50))
            .WaitAsync(Guard, Cancellation);

        Assert.Equal(new SmsDelivery(false, SmsFailureReasons.Timeout), delivery);
    }

    [Fact]
    public async Task A_caller_that_cancels_during_the_body_is_not_reported_as_a_timeout()
    {
        using var host = SmsTestHost.WithInMobile(StallingTheBody(), timeout: TimeSpan.FromMinutes(1));
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        caller.CancelAfter(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Client
            .SendAsync(new SmsMessage(TestPhone, TestBody), caller.Token)
            .WaitAsync(Guard, Cancellation));
    }

    [Fact]
    public async Task An_aborted_request_is_reported_as_a_timeout()
    {
        var handler = new RecordingHttpHandler((_, _) =>
            Task.FromException<HttpResponseMessage>(new OperationCanceledException()));

        Assert.Equal(
            new SmsDelivery(false, SmsFailureReasons.Timeout),
            await SendAsync(handler));
    }

    [Fact]
    public async Task Maps_a_transport_failure_to_a_request_failure()
    {
        var handler = new RecordingHttpHandler((_, _) =>
            Task.FromException<HttpResponseMessage>(new HttpRequestException("connection refused")));

        Assert.Equal(
            new SmsDelivery(false, SmsFailureReasons.RequestFailed),
            await SendAsync(handler));
    }

    [Fact]
    public async Task Maps_a_non_ok_response_to_an_http_error_carrying_the_provider_status()
    {
        var handler = RecordingHttpHandler.Answering(HttpStatusCode.BadRequest, "bad request");

        Assert.Equal(
            new SmsDelivery(false, SmsFailureReasons.HttpError, 400),
            await SendAsync(handler));
    }

    [Fact]
    public async Task Reports_success_for_an_accepted_send()
    {
        Assert.Equal(SmsDelivery.Sent, await SendAsync(Accepting()));
    }

    [Fact]
    public async Task Never_leaks_the_recipient_or_the_code_into_the_failure_line()
    {
        var logger = new RecordingLogger<InMobileSmsClient>();
        var handler = RecordingHttpHandler.Answering(HttpStatusCode.BadRequest, "bad request");

        await SendAsync(handler, logger);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(SmsFailureReasons.HttpError, entry.Fields["Reason"]);
        Assert.Equal(400, entry.Fields["ProviderStatus"]);

        var rendered = entry.Message + string.Join("|", entry.Fields.Values);
        Assert.DoesNotContain("22334455", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("123456", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Logs_nothing_when_the_provider_accepts_the_message()
    {
        var logger = new RecordingLogger<InMobileSmsClient>();

        await SendAsync(Accepting(), logger);

        Assert.Empty(logger.Entries);
    }

    private static RecordingHttpHandler Accepting() =>
        RecordingHttpHandler.Answering(HttpStatusCode.OK, """{"results":[]}""");

    private static RecordingHttpHandler StallingTheBody() =>
        new((_, _) => Task.FromResult(RecordingHttpHandler.StalledBody()));

    private static string? Recipient(RecordingHttpHandler handler) =>
        JsonDocument.Parse(Assert.Single(handler.Requests).Body!)
            .RootElement.GetProperty("messages")[0].GetProperty("to").GetString();

    private static async Task<SmsDelivery> SendAsync(
        RecordingHttpHandler handler,
        RecordingLogger<InMobileSmsClient>? logger = null,
        TimeSpan? timeout = null)
    {
        using var host = SmsTestHost.WithInMobile(handler, logger, timeout);

        return await host.Client.SendAsync(new SmsMessage(TestPhone, TestBody), Cancellation);
    }
}

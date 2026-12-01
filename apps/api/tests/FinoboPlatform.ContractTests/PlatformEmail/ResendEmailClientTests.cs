using System.Net;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Email;
using Xunit;

namespace FinoboPlatform.ContractTests.PlatformEmail;

/// <summary>
/// What the SDK-backed client puts on the wire and what it makes of every failure. The failure
/// half matters most: a send reported delivered when nothing arrived leaves the caller waiting.
/// </summary>
public sealed class ResendEmailClientTests
{
    private const string Recipient = "ny@finobo.dk";

    private const string Subject = "Bekræft din nye Finobo-mailadresse";

    private const string Html = "<p>Din kode er <strong>123456</strong>.</p>";

    private const string IdempotencyKey = "email-change/4f1c2b8e-0d5a-4b7e-9a3c-2e6f8d1b7c90";

    /// <summary>Bounds a send that should have hit its deadline, so a hang fails instead of stalling the suite.</summary>
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(5);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static EmailMessage Message => MessageFrom(EmailKind.Account);

    [Fact]
    public async Task Posts_to_the_send_endpoint_with_the_key_as_a_bearer_credential()
    {
        var handler = ScriptedResendHandler.Accepting();

        Assert.Equal(EmailDelivery.Sent, await SendAsync(handler));

        var call = Assert.Single(handler.Calls);
        Assert.Equal(HttpMethod.Post, call.Method);
        Assert.Equal(new Uri("https://api.resend.com/emails"), call.Uri);
        Assert.Equal($"Bearer {EmailTestHost.ApiKey}", call.Authorization);
    }

    [Fact]
    public async Task Presents_the_messages_idempotency_key()
    {
        var handler = ScriptedResendHandler.Accepting();

        await SendAsync(handler);

        Assert.Equal(IdempotencyKey, Assert.Single(handler.Calls).IdempotencyKey);
    }

    [Theory]
    [MemberData(nameof(EmailTestHost.Kinds), MemberType = typeof(EmailTestHost))]
    public async Task Sends_each_kind_from_its_own_address(EmailKind kind)
    {
        var handler = ScriptedResendHandler.Accepting();
        using var host = EmailTestHost.WithResend(handler);

        await host.Email.SendAsync(MessageFrom(kind), Cancellation);

        using var sent = JsonDocument.Parse(Assert.Single(handler.Calls).Body!);
        Assert.Equal(EmailTestHost.SenderAddress(kind), sent.RootElement.GetProperty("from").GetString());
    }

    [Fact]
    public async Task Sends_the_recipient_the_subject_and_the_html()
    {
        var handler = ScriptedResendHandler.Accepting();

        await SendAsync(handler);

        using var sent = JsonDocument.Parse(Assert.Single(handler.Calls).Body!);
        Assert.Equal(Recipient, Assert.Single(sent.RootElement.GetProperty("to").EnumerateArray()).GetString());
        Assert.Equal(Subject, sent.RootElement.GetProperty("subject").GetString());
        Assert.Equal(Html, sent.RootElement.GetProperty("html").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_refusal_is_an_http_error_carrying_the_status(HttpStatusCode status)
    {
        var handler = ScriptedResendHandler.Refusing(status);

        var delivery = await SendAsync(handler);

        Assert.Equal(EmailDelivery.Failed(EmailFailureReasons.HttpError, (int)status), delivery);
    }

    [Fact]
    public async Task An_unreachable_provider_is_a_request_failure()
    {
        Assert.Equal(
            EmailDelivery.Failed(EmailFailureReasons.RequestFailed),
            await SendAsync(ScriptedResendHandler.Unreachable()));
    }

    [Fact]
    public async Task A_stalled_provider_is_a_timeout()
    {
        var delivery = await SendAsync(ScriptedResendHandler.Stalling(), TimeSpan.FromMilliseconds(50))
            .WaitAsync(Guard, Cancellation);

        Assert.Equal(EmailDelivery.Failed(EmailFailureReasons.Timeout), delivery);
    }

    [Fact]
    public async Task A_cancellation_the_caller_asked_for_is_left_to_propagate()
    {
        using var cancelled = new CancellationTokenSource();
        var handler = new ScriptedResendHandler(async token =>
        {
            await cancelled.CancelAsync();
            await Task.Delay(TimeSpan.FromSeconds(5), token);

            return ScriptedResendHandler.Response(HttpStatusCode.OK, ScriptedResendHandler.Accepted);
        });

        using var host = EmailTestHost.WithResend(handler);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Email.SendAsync(Message, cancelled.Token));
    }

    // The stall comes after the headers, which only HttpClient.Timeout still covers.
    [Fact]
    public async Task A_provider_that_stalls_the_body_is_a_timeout()
    {
        var delivery = await SendAsync(StallingTheBody(), TimeSpan.FromMilliseconds(50))
            .WaitAsync(Guard, Cancellation);

        Assert.Equal(EmailDelivery.Failed(EmailFailureReasons.Timeout), delivery);
    }

    [Fact]
    public async Task A_caller_that_cancels_during_the_body_is_left_to_propagate()
    {
        using var host = EmailTestHost.WithResend(StallingTheBody(), TimeSpan.FromMinutes(1));
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        caller.CancelAfter(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Email.SendAsync(Message, caller.Token).WaitAsync(Guard, Cancellation));
    }

    [Fact]
    public async Task The_failure_line_carries_the_reason_and_status_and_neither_the_recipient_nor_the_body()
    {
        var handler = ScriptedResendHandler.Refusing(HttpStatusCode.UnprocessableEntity);
        using var host = EmailTestHost.WithResend(handler);

        await host.Email.SendAsync(Message, Cancellation);

        var entry = Assert.Single(host.Logs.Records, log => log.Category == typeof(ResendEmailClient).FullName);
        Assert.Equal(EmailFailureReasons.HttpError, entry.Fields["Reason"]);
        Assert.Equal(422, entry.Fields["ProviderStatus"]);
        var line = entry.Message + string.Join("|", entry.Fields.Values);
        Assert.DoesNotContain(Recipient, line, StringComparison.Ordinal);
        Assert.DoesNotContain("123456", line, StringComparison.Ordinal);
    }

    private static EmailMessage MessageFrom(EmailKind kind) => new(kind, Recipient, Subject, Html, IdempotencyKey);

    private static ScriptedResendHandler StallingTheBody() =>
        new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StalledContent() }));

    private static async Task<EmailDelivery> SendAsync(ScriptedResendHandler handler, TimeSpan? timeout = null)
    {
        using var host = EmailTestHost.WithResend(handler, timeout);

        return await host.Email.SendAsync(Message, Cancellation);
    }
}

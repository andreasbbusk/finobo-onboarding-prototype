using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Email;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinoboPlatform.ContractTests.PlatformEmail;

/// <summary>Which client a configuration registers, and what each stand-in does with a send.</summary>
public sealed class PlatformEmailStandInTests
{
    private const string Recipient = "ny@finobo.dk";

    private const string Subject = "Bekræft din nye Finobo-mailadresse";

    private const string Html = "<p>Din kode er <strong>123456</strong>.</p>";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_a_key_the_stub_reports_delivered_where_logging_is_allowed()
    {
        using var host = EmailTestHost.With(new ResendOptions { LogWhenUnconfigured = true });

        Assert.IsType<LoggingEmailClient>(host.Email);
        Assert.Equal(EmailDelivery.Sent, await SendAsync(host));
    }

    // No form of the address may sit beside the code in a log line, masked or not.
    [Fact]
    public async Task The_stub_logs_the_body_and_no_recipient()
    {
        using var host = EmailTestHost.With(new ResendOptions { LogWhenUnconfigured = true });

        await SendAsync(host);

        var entry = Assert.Single(host.Logs.Records, log => log.Category == typeof(LoggingEmailClient).FullName);
        var line = entry.Message + "|" + string.Join("|", entry.Fields.Values);
        Assert.Equal(Html, entry.Fields["Html"]);
        Assert.False(entry.Fields.ContainsKey("To"));
        Assert.DoesNotContain(Recipient, line, StringComparison.Ordinal);
        Assert.DoesNotContain("n***@finobo.dk", line, StringComparison.Ordinal);
        Assert.DoesNotContain("@finobo.dk", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_key_it_fails_closed_where_logging_is_not_allowed()
    {
        using var host = EmailTestHost.With(new ResendOptions { LogWhenUnconfigured = false });

        Assert.IsType<UnconfiguredEmailClient>(host.Email);
        Assert.Equal(EmailDelivery.Failed(EmailFailureReasons.NotConfigured), await SendAsync(host));
    }

    // The registered type, not the outcome: a client pointed at Resend without a key would
    // fail too, and must not pass for the fail-closed stand-in.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Addresses_without_a_key_are_treated_as_none(string? apiKey)
    {
        var options = EmailTestHost.Configured();
        options.ApiKey = apiKey;

        using var host = EmailTestHost.With(options);

        Assert.IsType<UnconfiguredEmailClient>(host.Email);
    }

    [Theory]
    [MemberData(nameof(EmailTestHost.Kinds), MemberType = typeof(EmailTestHost))]
    public void A_key_without_an_address_for_every_kind_refuses_to_register(EmailKind kind)
    {
        var options = EmailTestHost.Configured();
        options.Senders.Remove(kind);

        var refusal = Assert.Throws<OptionsValidationException>(() => EmailTestHost.With(options));

        Assert.Contains(ResendOptions.SenderKey(kind), refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_key_and_every_address_produce_the_resend_client()
    {
        using var host = EmailTestHost.With(EmailTestHost.Configured());

        Assert.IsType<ResendEmailClient>(host.Email);
    }

    private static Task<EmailDelivery> SendAsync(EmailTestHost host) =>
        host.Email.SendAsync(
            new EmailMessage(EmailKind.Account, Recipient, Subject, Html, "email-change/test"),
            Cancellation);
}

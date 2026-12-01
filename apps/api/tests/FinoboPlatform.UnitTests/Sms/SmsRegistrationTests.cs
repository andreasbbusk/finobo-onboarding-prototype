using FinoboPlatform.Core.Sms;
using FinoboPlatform.Infrastructure.Sms;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.Sms;

/// <summary>
/// Which of the three SMS clients a configuration produces, picked once at registration from the
/// two credentials and a logging flag.
/// </summary>
public sealed class SmsRegistrationTests
{
    private const string TestPhone = "+4522334455";

    private const string TestBody = "Din Finobo kode er 123456.";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_credentials_the_stub_reports_delivered_where_logging_is_allowed()
    {
        var delivery = await SendAsync(new InMobileOptions { LogWhenUnconfigured = true });

        Assert.Equal(SmsDelivery.Sent, delivery);
    }

    [Fact]
    public async Task The_stub_logs_the_masked_recipient_and_the_whole_body()
    {
        var logger = new RecordingLogger<LoggingSmsClient>();

        await SendAsync(new InMobileOptions { LogWhenUnconfigured = true }, logger);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal("*********55", entry.Fields["To"]);
        Assert.Equal(TestBody, entry.Fields["Body"]);
        Assert.DoesNotContain(
            TestPhone,
            entry.Message + string.Join("|", entry.Fields.Values),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Without_credentials_the_stub_is_the_logging_client_where_logging_is_allowed()
    {
        using var host = SmsTestHost.With(new InMobileOptions { LogWhenUnconfigured = true });

        Assert.IsType<LoggingSmsClient>(host.Client);
    }

    [Fact]
    public async Task Without_credentials_it_fails_closed_where_logging_is_not_allowed()
    {
        var delivery = await SendAsync(new InMobileOptions { LogWhenUnconfigured = false });

        Assert.Equal(new SmsDelivery(false, SmsFailureReasons.NotConfigured), delivery);
    }

    [Theory]
    [InlineData("test-api-key", null)]
    [InlineData(null, "Finobo")]
    [InlineData("test-api-key", "   ")]
    public async Task One_credential_alone_is_treated_as_none(string? apiKey, string? sender)
    {
        var delivery = await SendAsync(new InMobileOptions
        {
            ApiKey = apiKey,
            Sender = sender,
            LogWhenUnconfigured = false,
        });

        Assert.Equal(new SmsDelivery(false, SmsFailureReasons.NotConfigured), delivery);
    }

    [Fact]
    public void Both_credentials_produce_the_inmobile_client()
    {
        using var host = SmsTestHost.With(new InMobileOptions
        {
            ApiKey = SmsTestHost.ApiKey,
            Sender = SmsTestHost.Sender,
        });

        Assert.IsType<InMobileSmsClient>(host.Client);
    }

    private static async Task<SmsDelivery> SendAsync(
        InMobileOptions options,
        RecordingLogger<LoggingSmsClient>? logger = null)
    {
        using var host = SmsTestHost.With(options, logger);

        return await host.Client.SendAsync(new SmsMessage(TestPhone, TestBody), Cancellation);
    }
}

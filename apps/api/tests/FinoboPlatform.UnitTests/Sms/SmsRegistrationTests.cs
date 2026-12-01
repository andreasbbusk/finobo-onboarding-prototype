using FinoboPlatform.Core.Sms;
using FinoboPlatform.Core.Sms.Interfaces;
using FinoboPlatform.Infrastructure.Sms;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.UnitTests.Sms;

/// <summary>The prototype's one SMS client: it logs the message and reports it delivered, so the OTP flow goes on.</summary>
public sealed class SmsRegistrationTests
{
    private const string TestPhone = "+4522334455";

    private const string TestBody = "Din Finobo kode er 1234.";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void The_registration_produces_the_logging_client()
    {
        using var provider = new ServiceCollection().AddLogging().AddPlatformSms().BuildServiceProvider();

        Assert.IsType<LoggingSmsClient>(provider.GetRequiredService<ISmsClient>());
    }

    [Fact]
    public async Task A_send_reports_delivered()
    {
        var delivery = await new LoggingSmsClient(new RecordingLogger<LoggingSmsClient>())
            .SendAsync(new SmsMessage(TestPhone, TestBody), Cancellation);

        Assert.Equal(SmsDelivery.Sent, delivery);
    }

    [Fact]
    public async Task A_send_logs_the_masked_recipient_and_the_whole_body()
    {
        var logger = new RecordingLogger<LoggingSmsClient>();

        await new LoggingSmsClient(logger).SendAsync(new SmsMessage(TestPhone, TestBody), Cancellation);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal("*********55", entry.Fields["To"]);
        Assert.Equal(TestBody, entry.Fields["Body"]);
        Assert.DoesNotContain(
            TestPhone,
            entry.Message + string.Join("|", entry.Fields.Values),
            StringComparison.Ordinal);
    }
}

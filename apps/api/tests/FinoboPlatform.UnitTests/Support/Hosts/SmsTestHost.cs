using FinoboPlatform.Core;
using FinoboPlatform.Core.Sms.Interfaces;
using FinoboPlatform.Infrastructure.Sms;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.UnitTests.Support.Hosts;

/// <summary>
/// The SMS client as the application registers it, with a scripted handler at the socket. Tests
/// resolve <see cref="ISmsClient"/>, because which client a configuration produces is the subject.
/// </summary>
internal sealed class SmsTestHost : IDisposable
{
    /// <summary>The inMobile key the configured client is given.</summary>
    internal const string ApiKey = "test-api-key";

    /// <summary>The sender name the configured client is given.</summary>
    internal const string Sender = "Finobo";

    private readonly ServiceProvider _provider;

    private SmsTestHost(ServiceProvider provider) => _provider = provider;

    /// <summary>Whichever client the registration produced.</summary>
    internal ISmsClient Client => _provider.GetRequiredService<ISmsClient>();

    /// <summary>A configured inMobile client, answered by <paramref name="handler"/>.</summary>
    /// <param name="handler">Stands in for the provider's socket.</param>
    /// <param name="logger">Collects what the client logged, for the PII assertions.</param>
    /// <param name="timeout">Shortened by the timeout case, so a stall is measured in milliseconds.</param>
    internal static SmsTestHost WithInMobile(
        RecordingHttpHandler handler,
        RecordingLogger<InMobileSmsClient>? logger = null,
        TimeSpan? timeout = null)
    {
        var options = new InMobileOptions
        {
            ApiKey = ApiKey,
            Sender = Sender,
            Timeout = timeout ?? Timeouts.InMobileSmsSend,
        };

        var services = new ServiceCollection().AddLogging().AddPlatformSms(options);
        services.ConfigureHttpClientDefaults(builder =>
            builder.ConfigurePrimaryHttpMessageHandler(() => handler));

        if (logger is not null)
        {
            services.AddSingleton<ILogger<InMobileSmsClient>>(logger);
        }

        return new SmsTestHost(services.BuildServiceProvider());
    }

    /// <summary>Whatever <c>AddPlatformSms</c> registers for these settings.</summary>
    /// <param name="options">The credentials, and whether an unconfigured host may log.</param>
    /// <param name="logger">Collects what the stub logged, for the masking assertion.</param>
    internal static SmsTestHost With(InMobileOptions options, RecordingLogger<LoggingSmsClient>? logger = null)
    {
        var services = new ServiceCollection().AddLogging().AddPlatformSms(options);

        if (logger is not null)
        {
            services.AddSingleton<ILogger<LoggingSmsClient>>(logger);
        }

        return new SmsTestHost(services.BuildServiceProvider());
    }

    /// <summary>Disposes the container the client came from.</summary>
    public void Dispose() => _provider.Dispose();
}

using System.Net.Http.Headers;
using FinoboPlatform.Core.Sms.Interfaces;
using FinoboPlatform.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Sms;

/// <summary>Registers the SMS port and whichever client the configuration calls for.</summary>
public static class SmsStartup
{
    private const string ClientName = "inmobile";

    private const string BasicScheme = "Basic";

    /// <summary>
    /// Wires <see cref="ISmsClient"/>: inMobile with both credentials, otherwise the stand-in
    /// <see cref="InMobileOptions.LogWhenUnconfigured"/> selects, chosen once so it is inspectable. See
    /// <c>docs/api/modules/otp.md</c>.
    /// </summary>
    public static IServiceCollection AddPlatformSms(this IServiceCollection services, InMobileOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.IsConfigured)
        {
            return options.LogWhenUnconfigured
                ? services.AddSingleton<ISmsClient, LoggingSmsClient>()
                : services.AddSingleton<ISmsClient, UnconfiguredSmsClient>();
        }

        // Read outside the lambdas: AddHttpClient defers configuration, so a missing credential would surface
        // on the first send, not at startup.
        var credential = InMobileSmsClient.BasicCredential(options.ApiKey!);
        var sender = options.Sender!;

        // A named client and a factory: the constructor takes a sender id no container resolves, so the typed
        // form fails ValidateOnBuild. See docs/api/reference/cross-cutting.md.
        services.AddHttpClient(ClientName, client => Configure(client, options, credential))
            .AddTypedClient<ISmsClient>((http, provider) =>
                new InMobileSmsClient(http, sender, provider.GetRequiredService<ILogger<InMobileSmsClient>>()));

        return services;
    }

    private static void Configure(HttpClient client, InMobileOptions options, string credential)
    {
        client.BaseAddress = HttpClientAddress.WithTrailingSlash(options.BaseAddress);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(BasicScheme, credential);

        // HttpClient.Timeout carries the deadline because only it spans buffering the body.
        client.Timeout = options.Timeout;
    }
}

using System.Collections.Frozen;
using FinoboPlatform.Core.Email.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Resend;

namespace FinoboPlatform.Email;

/// <summary>Registers the email port and whichever client the options call for.</summary>
public static class PlatformEmailStartup
{
    /// <summary>Wires <see cref="IEmailClient"/> to Resend, or with no API key to the stand-in <see cref="ResendOptions.LogWhenUnconfigured"/> selects.</summary>
    /// <exception cref="OptionsValidationException">The API key is set and a sender address is not.</exception>
    public static IServiceCollection AddPlatformEmail(this IServiceCollection services, ResendOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.HasApiKey)
        {
            return options.LogWhenUnconfigured
                ? services.AddSingleton<IEmailClient, LoggingEmailClient>()
                : services.AddSingleton<IEmailClient, UnconfiguredEmailClient>();
        }

        // A key without every sender address is a misconfiguration, so the host refuses to start.
        options.ThrowUnlessConfigured();
        var senders = options.Senders.ToFrozenDictionary();

        // The SDK's client throws by default, and ResendEmailClient classifies failures by
        // exception rather than by an unsuccessful ResendResponse. HttpClient.Timeout carries the
        // deadline because only it spans buffering the body.
        services.AddResend(resend => resend.ApiToken = options.ApiKey!)
            .ConfigureHttpClient(http => http.Timeout = options.Timeout);

        // Scoped because AddResend's IResend takes the scoped IOptionsSnapshot; a singleton
        // would resolve it from the root provider on the first send and throw.
        services.AddScoped<IEmailClient>(provider => new ResendEmailClient(
            provider.GetRequiredService<IResend>(),
            senders,
            provider.GetRequiredService<ILogger<ResendEmailClient>>()));

        return services;
    }
}

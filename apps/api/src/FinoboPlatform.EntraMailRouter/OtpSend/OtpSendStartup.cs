using FinoboPlatform.Core;
using FinoboPlatform.Email;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.Options;

namespace FinoboPlatform.EntraMailRouter.OtpSend;

/// <summary>What the callout needs to mail its code: Resend, the send cap, issue reporting and the handler.</summary>
internal static class OtpSendStartup
{
    /// <summary>Registers the code's send.</summary>
    /// <exception cref="OptionsValidationException">The <c>Resend</c> section lacks the API key or a sender address.</exception>
    internal static void AddOtpSend(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddPlatformEmail(RequiredResendOptions(builder.Configuration));
        builder.Services.AddPlatformIssueReporting();
        builder.Services.AddSingleton<RecipientSendCap>();
        builder.Services.AddScoped<OtpSendHandler>();
    }

    // No stand-in in any environment: the logging one writes the body, and with it the code, to the log.
    private static ResendOptions RequiredResendOptions(IConfiguration configuration)
    {
        var options = ResendOptions.From(configuration, Timeouts.EntraMailRouterResendSend);
        options.ThrowUnlessConfigured();

        return options;
    }
}

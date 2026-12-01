using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Otp;
using FinoboPlatform.Core.Modules.Otp.Interfaces;
using FinoboPlatform.Core.Sms.Interfaces;
using FinoboPlatform.Infrastructure.Otp;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinoboPlatform.Api.Modules.Otp;

/// <summary>Registers what the OTP endpoints resolve.</summary>
internal static class OtpModuleStartup
{
    /// <summary>The prototype's demo code, which replaces the SMS: see <c>docs/api/modules/otp.md</c>.</summary>
    internal const string FixedCodeKey = "Otp:FixedCode";

    /// <summary>Registers the attempt store, the clock, the null HubSpot upload and the OTP service.</summary>
    internal static void AddOtpModule(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var fixedCode = FixedCode(builder.Configuration);

        builder.Services.AddPlatformOtpAttempts();

        // The quota counters and the expiry both read it, so the module supplies one
        // rather than depending on another feature's registration having run first.
        builder.Services.TryAddSingleton(TimeProvider.System);

        // TryAdd, so a real upload registered ahead of the module replaces the one that drops every number.
        builder.Services.TryAddSingleton<IHubSpotUpload, NullHubSpotUpload>();

        // A factory: the codec and the proof writer exist only with a proof secret, so the plain form would
        // fail host start. See docs/api/reference/cross-cutting.md.
        builder.Services.AddScoped(scope => new OtpService(
            scope.GetRequiredService<IOtpAttemptStore>(),
            scope.GetRequiredService<IOtpChallengeCodec>(),
            scope.GetRequiredService<IPhoneVerifiedProofWriter>(),
            scope.GetRequiredService<ISmsClient>(),
            scope.GetRequiredService<TimeProvider>(),
            fixedCode));
    }

    // Checked at start, so a code the verify request would refuse can never be configured.
    /// <exception cref="InvalidOperationException">The configured code is not exactly four digits.</exception>
    private static string? FixedCode(ConfigurationManager configuration)
    {
        if (configuration[FixedCodeKey]?.Trim() is not { Length: > 0 } configured)
        {
            return null;
        }

        return configured.Length == OtpCode.Length && configured.All(char.IsAsciiDigit)
            ? configured
            : throw new InvalidOperationException($"{FixedCodeKey} must be exactly {OtpCode.Length} digits.");
    }
}

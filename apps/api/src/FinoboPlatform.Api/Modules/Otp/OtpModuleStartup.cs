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
    /// <summary>Registers the attempt store, the clock, the null HubSpot upload and the OTP service.</summary>
    internal static void AddOtpModule(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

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
            scope.GetRequiredService<TimeProvider>()));
    }
}

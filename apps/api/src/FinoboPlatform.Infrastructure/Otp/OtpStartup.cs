using FinoboPlatform.Core.Modules.Otp.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.Infrastructure.Otp;

/// <summary>Registers the OTP module's adapters.</summary>
public static class OtpStartup
{
    /// <summary>Wires the per-number quota counters.</summary>
    public static IServiceCollection AddPlatformOtpAttempts(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Singleton, because the counters are the state: scoped, every request would get
        // an empty store and no quota would ever be reached.
        return services.AddSingleton<IOtpAttemptStore, InMemoryOtpAttemptStore>();
    }
}

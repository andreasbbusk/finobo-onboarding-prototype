using FinoboPlatform.Core.Sms.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.Infrastructure.Sms;

/// <summary>Registers the SMS port. See <c>docs/api/modules/otp.md</c>.</summary>
public static class SmsStartup
{
    /// <summary>
    /// Registers <see cref="LoggingSmsClient"/>: the prototype sends no SMS. The tester types the fixed code from
    /// <c>Otp:FixedCode</c>, and locally the log shows a random one.
    /// </summary>
    public static IServiceCollection AddPlatformSms(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddSingleton<ISmsClient, LoggingSmsClient>();
    }
}

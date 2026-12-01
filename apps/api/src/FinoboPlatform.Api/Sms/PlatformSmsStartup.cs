using FinoboPlatform.Infrastructure.Sms;

namespace FinoboPlatform.Api.Sms;

/// <summary>Host wiring for the SMS port.</summary>
internal static class PlatformSmsStartup
{
    /// <summary>Registers the SMS client the OTP module sends through.</summary>
    internal static void AddPlatformSms(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddPlatformSms();
    }
}

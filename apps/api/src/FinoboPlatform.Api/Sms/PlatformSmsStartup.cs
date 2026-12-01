using FinoboPlatform.Infrastructure.Sms;

namespace FinoboPlatform.Api.Sms;

/// <summary>Registers the one SMS client every module that texts resolves.</summary>
internal static class PlatformSmsStartup
{
    /// <summary>Binds the <c>InMobile</c> section and registers the client the environment calls for.</summary>
    internal static void AddPlatformSms(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddPlatformSms(SmsSettings(builder));
    }

    private static InMobileOptions SmsSettings(WebApplicationBuilder builder)
    {
        var options = new InMobileOptions();
        builder.Configuration.GetSection(InMobileOptions.SectionName).Bind(options);

        options.LogWhenUnconfigured = PlatformEnvironments.LogsInsteadOfSending(builder.Environment);

        return options;
    }
}

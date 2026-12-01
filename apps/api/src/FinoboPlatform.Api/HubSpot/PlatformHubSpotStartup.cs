using FinoboPlatform.Infrastructure.HubSpot;

namespace FinoboPlatform.Api.HubSpot;

/// <summary>HubSpot transport wiring, shared by every feature that calls HubSpot.</summary>
internal static class PlatformHubSpotStartup
{
    /// <summary>
    /// Binds the <c>HubSpot</c> section and registers the transport once, so a feature that calls HubSpot
    /// resolves it rather than registering a second pipeline.
    /// </summary>
    /// <returns>Whether the real transport was registered, which takes an access token.</returns>
    internal static bool AddPlatformHubSpot(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = new HubSpotOptions();
        builder.Configuration.GetSection(HubSpotOptions.SectionName).Bind(options);

        options.LogWhenUnconfigured = PlatformEnvironments.LogsInsteadOfSending(builder.Environment);

        return builder.Services.AddPlatformHubSpot(options);
    }
}

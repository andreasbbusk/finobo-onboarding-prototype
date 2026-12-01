using FinoboPlatform.Core.Modules.Address;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinoboPlatform.Api.Modules.Address;

/// <summary>Registers what the address endpoints resolve.</summary>
internal static class AddressModuleStartup
{
    /// <summary>Registers the address provider, the clock, issue reporting and the address service.</summary>
    internal static void AddAddressModule(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddPlatformRaadtilbolig(ProviderSettings(builder));

        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddPlatformIssueReporting();

        // A factory: ValidateOnBuild would demand IEnrichmentCache, which exists only with a connection
        // string. See docs/api/reference/cross-cutting.md.
        builder.Services.AddScoped(scope => new AddressService(
            scope.GetRequiredService<IAddressProvider>(),
            scope.GetRequiredService<IEnrichmentCache>(),
            scope.GetRequiredService<TimeProvider>(),
            scope.GetRequiredService<IIssueReporter>()));
    }

    private static RaadtilboligOptions ProviderSettings(WebApplicationBuilder builder)
    {
        var options = new RaadtilboligOptions();
        builder.Configuration.GetSection(RaadtilboligOptions.SectionName).Bind(options);

        return options;
    }
}

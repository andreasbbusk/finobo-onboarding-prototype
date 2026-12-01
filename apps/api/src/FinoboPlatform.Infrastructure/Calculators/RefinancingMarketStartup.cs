using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.Infrastructure.Calculators;

/// <summary>Registers the market a refinancing calculation assumes.</summary>
public static class RefinancingMarketStartup
{
    private const string Section = RefinancingMarketOptions.SectionName;

    /// <summary>Registers Raadtilbolig's live rates where they are switched on, and the configured market otherwise.</summary>
    /// <exception cref="InvalidOperationException">A market setting is not set or is invalid.</exception>
    public static IServiceCollection AddPlatformRefinancingMarket(
        this IServiceCollection services,
        RefinancingMarketOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        // Every setting is checked now rather than on first use, so an invalid one fails the start.
        var configured = new ConfiguredMarketAssumptions(options);
        var useRaadtilboligRates = RequiredSetting.Of(
            options.UseRaadtilboligRates,
            Section,
            nameof(RefinancingMarketOptions.UseRaadtilboligRates));
        var timeout = PositiveTimeout(options.RaadtilboligRatesTimeout);

        return useRaadtilboligRates
            ? services.AddPlatformRaadtilboligRates(configured, timeout)
            : services.AddSingleton<IMarketAssumptionsSource>(configured);
    }

    private static TimeSpan PositiveTimeout(TimeSpan timeout) =>
        timeout > TimeSpan.Zero
            ? timeout
            : throw SettingRefusal.Of(Section, $"{nameof(RefinancingMarketOptions.RaadtilboligRatesTimeout)} must be above zero");
}

using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Calculators;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;

namespace FinoboPlatform.Api.Modules.Calculators;

/// <summary>Registers what the calculator endpoints resolve.</summary>
internal static class CalculatorsModuleStartup
{
    /// <summary>Registers issue reporting, the market, the zones, the refinancing Director and the run service.</summary>
    /// <exception cref="InvalidOperationException">The configured market or zones are missing or invalid.</exception>
    internal static void AddCalculatorsModule(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddPlatformIssueReporting();

        // Built now rather than on first use, so an invalid market or zone setting fails the start. Live rates
        // send through the Raadtilbolig transport the address module registers.
        var market = Settings<RefinancingMarketOptions>(builder, RefinancingMarketOptions.SectionName);
        var zones = Settings<RefinancingZoneOptions>(builder, RefinancingZoneOptions.SectionName);
        builder.Services.AddPlatformRefinancingMarket(market);
        builder.Services.AddSingleton(ConfiguredZoneUplifts.From(zones));
        builder.Services.AddSingleton<IRefinancingDirector, RefinancingDirector>();

        // A factory: ValidateOnBuild would demand ICalculatorRepository, which exists only with a connection
        // string. See docs/api/reference/cross-cutting.md.
        builder.Services.AddScoped<ICalculatorRunner>(scope => new CalculatorsService(
            scope.GetRequiredService<IRefinancingDirector>(),
            scope.GetRequiredService<ICalculatorRepository>(),
            scope.GetRequiredService<IIssueReporter>()));
    }

    private static TOptions Settings<TOptions>(WebApplicationBuilder builder, string sectionName)
        where TOptions : new()
    {
        var options = new TOptions();
        builder.Configuration.GetSection(sectionName).Bind(options);

        return options;
    }
}

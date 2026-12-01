using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.Telemetry;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.HubSpot.Banks;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinoboPlatform.Api.Modules.Onboarding;

/// <summary>Registers what the onboarding endpoints resolve.</summary>
internal static class OnboardingModuleStartup
{
    /// <summary>
    /// Registers the loan limits' publication in the document, issue reporting, cron monitoring, the plus-address
    /// policy, the null HubSpot upload, the onboarding services, the bank list and, where a database is configured, the
    /// unclaimed case purge and the daily bank list refresh.
    /// </summary>
    /// <param name="databaseRegistered">What <c>AddPlatformDatabase</c> returned.</param>
    internal static void AddOnboardingModule(this WebApplicationBuilder builder, bool databaseRegistered)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // One instance, so the daily run and every request share the one refresh in flight.
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<BankListRefresh>();
        builder.Services.AddSingleton<IBankListRefresh>(services => services.GetRequiredService<BankListRefresh>());

        // The build starts the host, so the purge and the refresh run only where there is a database to write.
        if (databaseRegistered)
        {
            builder.Services.AddHostedService<UnclaimedCasePurge>();
            builder.Services.AddHostedService(services => services.GetRequiredService<BankListRefresh>());
        }

        builder.Services.Configure<OpenApiOptions>(
            PlatformOpenApiStartup.DocumentName,
            options => options.AddSchemaTransformer<LoanLimitsSchemaTransformer>());

        builder.Services.AddPlatformIssueReporting();
        builder.Services.AddRequestAnalytics();
        builder.Services.AddPlatformCronMonitoring();
        builder.AddPlatformPlusAddressPolicy();

        // TryAdd, so a real upload registered ahead of the module replaces the one that drops every lead.
        builder.Services.TryAddSingleton<IHubSpotUpload, NullHubSpotUpload>();

        // Transient, as the typed HubSpot client under it is.
        builder.Services.AddTransient<IBankSource, HubSpotBankSource>();

        // Factories because ValidateOnBuild resolves every visible implementation type, and the tenant
        // and store collaborators exist only where configured. See docs/api/reference/cross-cutting.md.
        builder.Services.AddScoped(scope => new OnboardingCaseService(
            scope.GetRequiredService<IPersonProvisioner>(),
            scope.GetRequiredService<IOnboardingRepository>(),
            scope.GetRequiredService<IHouseholdService>(),
            scope.GetRequiredService<ICalculatorRunner>()));

        builder.Services.AddScoped(scope => new BankListService(
            scope.GetRequiredService<IBankRepository>(),
            scope.GetRequiredService<IBankListRefresh>(),
            scope.GetRequiredService<TimeProvider>()));

        builder.Services.AddScoped(scope => new OnboardingService(
            scope.GetRequiredService<Registration>(),
            scope.GetRequiredService<IPersonProvisioner>(),
            scope.GetRequiredService<IHouseholdService>(),
            scope.GetRequiredService<PlusAddressPolicy>(),
            scope.GetRequiredService<OnboardingCaseService>(),
            scope.GetRequiredService<IOnboardingRepository>(),
            scope.GetRequiredService<IOnboardingRecallRepository>(),
            scope.GetRequiredService<ICalculatorRunner>(),
            scope.GetRequiredService<IAnalyticsClient>(),
            scope.GetRequiredService<RequestAnalyticsService>(),
            scope.GetRequiredService<ILogger<OnboardingService>>()));
    }
}

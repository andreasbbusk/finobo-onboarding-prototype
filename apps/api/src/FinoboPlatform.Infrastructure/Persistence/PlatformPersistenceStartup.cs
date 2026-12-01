using Azure.Core;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Address;
using FinoboPlatform.Infrastructure.Persistence.Auth;
using FinoboPlatform.Infrastructure.Persistence.Calculators;
using FinoboPlatform.Infrastructure.Persistence.Connection;
using FinoboPlatform.Infrastructure.Persistence.Households;
using FinoboPlatform.Infrastructure.Persistence.Meetings;
using FinoboPlatform.Infrastructure.Persistence.Onboarding;
using FinoboPlatform.Infrastructure.Persistence.People;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace FinoboPlatform.Infrastructure.Persistence;

/// <summary>
/// Composition of the persistence layer, so the host wires it with one call and the
/// provider choice stays here. See <c>docs/api/reference/data-layer.md</c>.
/// </summary>
public static class PlatformPersistenceStartup
{
    /// <summary>Registers the context, the RLS scope factory, the repositories and the RPC wrappers.</summary>
    /// <param name="configuredConnectionString">As configured; the pool settings are applied on top.</param>
    /// <param name="tripwire">Whether a query outside a scope throws before it reaches the database.</param>
    /// <param name="credential">Used only where the connection string carries no password.</param>
    public static IServiceCollection AddPlatformPersistence(
        this IServiceCollection services,
        string configuredConnectionString,
        ScopeTripwire tripwire,
        TokenCredential? credential = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        AddContext(services, configuredConnectionString, tripwire, credential);

        services.AddScoped<PlatformScopeFactory>();

        services.AddScoped<IPersonDirectory, PersonDirectory>();
        services.AddScoped<IPersonProvisioner, PersonProvisioner>();

        // TryAdd because a host that wired identity first has already registered it.
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<IEnrichmentCache, EnrichmentCacheRepository>();
        services.AddScoped<IOnboardingRepository, OnboardingRepository>();
        services.AddScoped<ICalculatorRepository, CalculatorRepository>();
        services.AddScoped<IHouseholdRepository, HouseholdRepository>();
        services.AddScoped<IMeetingBookingRepository, MeetingBookingRepository>();
        services.AddScoped<IMeetingClosedDayRepository, MeetingClosedDayRepository>();
        services.AddScoped<IFinoboConsultantRepository, FinoboConsultantRepository>();
        services.AddScoped<IBankRepository, BankRepository>();

        services.AddScoped<OnboardingRpc>();
        services.AddScoped<CalculatorRpc>();
        services.AddScoped<ConsentRpc>();

        return services;
    }

    private static void AddContext(
        IServiceCollection services,
        string configuredConnectionString,
        ScopeTripwire tripwire,
        TokenCredential? credential)
    {
        var tokenAuthenticated = TryAddTokenDataSource(services, configuredConnectionString, credential);

        services.AddDbContext<PlatformDbContext>((provider, options) =>
        {
            PlatformConnection.UseNpgsqlSessionMode(
                options,
                configuredConnectionString,
                tokenAuthenticated ? provider.GetRequiredService<NpgsqlDataSource>() : null);

            if (tripwire is ScopeTripwire.Armed)
            {
                // Stateless, so one instance serves every context.
                options.AddInterceptors(new RequireScopeInterceptor());
            }
        });
    }

    private static bool TryAddTokenDataSource(
        IServiceCollection services,
        string configuredConnectionString,
        TokenCredential? credential)
    {
        // Rechecked so a supplied credential never overrides a configured password.
        if (credential is null || !PlatformConnection.NeedsAccessToken(configuredConnectionString))
        {
            return false;
        }

        // Built on first resolve, so the container owns and disposes it with its renewal timer.
        services.AddSingleton(_ =>
            PlatformConnection.TokenAuthenticated(configuredConnectionString, credential));

        return true;
    }
}

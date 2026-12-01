using Azure.Core;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Invites.Interfaces;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Dashboard.Interfaces;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Loans.Interfaces;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Person.Interfaces;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Address;
using FinoboPlatform.Infrastructure.Persistence.Auth;
using FinoboPlatform.Infrastructure.Persistence.Calculators;
using FinoboPlatform.Infrastructure.Persistence.Connection;
using FinoboPlatform.Infrastructure.Persistence.Dashboard;
using FinoboPlatform.Infrastructure.Persistence.Households;
using FinoboPlatform.Infrastructure.Persistence.Loans;
using FinoboPlatform.Infrastructure.Persistence.Meetings;
using FinoboPlatform.Infrastructure.Persistence.Onboarding;
using FinoboPlatform.Infrastructure.Persistence.People;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.Infrastructure.Persistence.ServiceTokens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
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
    /// <param name="householdOptions">
    /// The invite lifetime <see cref="HouseholdRepository"/> writes <c>expires_at</c> with.
    /// Optional so every other caller of this method — the tools host, the tests — keeps
    /// compiling unchanged; only <c>PlatformDatabaseStartup</c> binds it from configuration.
    /// </param>
    public static IServiceCollection AddPlatformPersistence(
        this IServiceCollection services,
        string configuredConnectionString,
        ScopeTripwire tripwire,
        TokenCredential? credential = null,
        HouseholdOptions? householdOptions = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        AddContext(services, configuredConnectionString, tripwire, credential);

        services.AddScoped<PlatformScopeFactory>();

        services.AddScoped<IPersonDirectory, PersonDirectory>();
        services.AddScoped<IPersonContactLookup, PersonContactLookup>();
        services.AddScoped<IPersonAccountLookup, PersonAccountLookup>();
        services.AddScoped<IPersonProvisioner, PersonProvisioner>();
        services.AddScoped<IPersonContactMirror, PersonContactMirror>();
        services.AddScoped<IRevocationFloorReader, PersonRevocationFloorReader>();
        services.AddScoped<IRevocationFloorWriter, PersonRevocationFloorWriter>();
        services.AddScoped<IEmailChangeFlowRepository, EmailChangeFlowRepository>();
        services.AddScoped<IPhoneChangeFlowRepository, PhoneChangeFlowRepository>();
        services.AddScoped<ISignUpFlowRepository, SignUpFlowRepository>();
        services.AddScoped<IPasswordResetFlowRepository, PasswordResetFlowRepository>();

        // The verification half and nothing else: mint, revoke and list are the CLI's,
        // bound only by AddServiceTokenAdministration. So a web host that resolves a
        // service-token store gets one that cannot write a token.
        services.AddScoped<IServiceTokenVerificationStore, ServiceTokenRepository>();

        // TryAdd because a host that wired identity first has already registered it.
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<IPersonRepository, PersonRepository>();
        services.AddScoped<IEnrichmentCache, EnrichmentCacheRepository>();
        services.AddScoped<IOnboardingRepository, OnboardingRepository>();
        services.AddScoped<IOnboardingRecallRepository, OnboardingRecallRepository>();
        services.AddScoped<ICalculatorRepository, CalculatorRepository>();
        services.AddScoped<IDashboardRepository, DashboardRepository>();
        // Through a factory, not as AddScoped<HouseholdRepository>(): the invite lifetime
        // is a plain value, not something the container can resolve on its own.
        var inviteTtl = (householdOptions ?? new HouseholdOptions()).InviteTtl;
        services.AddScoped(scope => new HouseholdRepository(
            scope.GetRequiredService<PlatformScopeFactory>(),
            scope.GetRequiredService<IPersonDirectory>(),
            scope.GetRequiredService<ILogger<HouseholdRepository>>(),
            scope.GetRequiredService<TimeProvider>(),
            inviteTtl));
        services.AddScoped<IHouseholdRepository>(scope => scope.GetRequiredService<HouseholdRepository>());
        services.AddScoped<IInviteeRepository>(scope => scope.GetRequiredService<HouseholdRepository>());
        services.AddScoped<ILoanRepository, LoanRepository>();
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

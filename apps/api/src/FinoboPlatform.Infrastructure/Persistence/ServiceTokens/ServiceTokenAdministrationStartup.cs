using FinoboPlatform.Core.ServiceTokens.Administration;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.Infrastructure.Persistence.ServiceTokens;

/// <summary>
/// The service-token lifecycle, for a host allowed to mint. Kept apart from <c>AddPlatformPersistence</c>,
/// which it requires, as the security boundary. See <c>docs/api/shared/service-tokens.md</c>.
/// </summary>
public static class ServiceTokenAdministrationStartup
{
    /// <summary>Registers the administration store and the service over it.</summary>
    public static IServiceCollection AddServiceTokenAdministration(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IServiceTokenAdministrationStore, ServiceTokenRepository>();
        services.AddScoped<ServiceTokenAdministration>();

        return services;
    }
}

using Azure.Core;
using Azure.Identity;
using FinoboPlatform.Api.Configuration;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Connection;
using FinoboPlatform.Infrastructure.Persistence.Households;
using FinoboPlatform.Infrastructure.Persistence.Scopes;

namespace FinoboPlatform.Api.Database;

/// <summary>
/// Wires the platform database into the host, together with the assertions that have to
/// hold before it serves a request. See <c>docs/api/reference/data-layer.md</c>.
/// </summary>
internal static class PlatformDatabaseStartup
{
    /// <summary>Name of the platform connection string. Shared so the startup check cannot misspell it.</summary>
    internal const string ConnectionStringName = "Platform";

    /// <summary>Registers persistence only where a platform connection string is configured.</summary>
    /// <returns>Whether persistence was registered.</returns>
    internal static bool AddPlatformDatabase(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var connectionString = builder.Configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        var credential = Credential(builder.Configuration, connectionString);

        // Bind the one key, not the section: Get<HouseholdOptions>() would leave
        // InviteTtl at TimeSpan.Zero whenever Household exists without that key.
        var householdOptions = new HouseholdOptions();
        if (builder.Configuration.GetValue<TimeSpan?>(
                $"{HouseholdOptions.SectionName}:{nameof(HouseholdOptions.InviteTtl)}") is { } lifetime
            && lifetime > TimeSpan.Zero)
        {
            householdOptions.InviteTtl = lifetime;
        }

        // Development only, which is narrower than "not production" on purpose: every
        // other environment, Staging included, is a rehearsal for production and should
        // show the same bare 42501 production will.
        builder.Services.AddPlatformPersistence(
            connectionString,
            builder.Environment.IsDevelopment() ? ScopeTripwire.Armed : ScopeTripwire.Disarmed,
            credential,
            householdOptions);

        // Before the connected-role check, so a missing token is not reported as a failed connection.
        if (credential is not null)
        {
            builder.Services.AddSingleton<TokenCredential>(credential);
            builder.Services.AddHostedService<AccessTokenStartupCheck>();
        }

        builder.Services.AddHostedService<ConnectedRoleStartupCheck>();

        return true;
    }

    private static DefaultAzureCredential? Credential(IConfiguration configuration, string connectionString) =>
        PlatformConnection.NeedsAccessToken(connectionString)
            ? PlatformAzureCredential.ForHost(configuration)
            : null;
}

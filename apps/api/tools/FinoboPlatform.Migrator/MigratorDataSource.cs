using Azure.Identity;
using FinoboPlatform.Infrastructure.Persistence.Connection;
using Npgsql;

namespace FinoboPlatform.Migrator;

/// <summary>Opens the database the settings describe.</summary>
internal static class MigratorDataSource
{
    /// <summary>A token-authenticated data source when a managed identity is configured, otherwise a plain one.</summary>
    internal static NpgsqlDataSource Open(MigratorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return settings.ManagedIdentityClientId is null
            ? NpgsqlDataSource.Create(settings.ConnectionString)
            : ManagedIdentityDataSource.Create(
                settings.ConnectionString,
                new ManagedIdentityCredential(
                    ManagedIdentityId.FromUserAssignedClientId(settings.ManagedIdentityClientId)));
    }
}

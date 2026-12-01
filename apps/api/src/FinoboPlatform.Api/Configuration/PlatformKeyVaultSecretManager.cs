using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Security.KeyVault.Secrets;
using FinoboPlatform.Api.Database;

namespace FinoboPlatform.Api.Configuration;

/// <summary>The library's <c>Section--Key</c> mapping, minus the connection string <c>api.bicep</c> owns.</summary>
internal sealed class PlatformKeyVaultSecretManager : KeyVaultSecretManager
{
    // The vault is the last configuration source, so a copy would outrank the database api.bicep
    // names for each environment and each preview (D182).
    private const string PlatformConnectionStringSecret =
        "ConnectionStrings--" + PlatformDatabaseStartup.ConnectionStringName;

    public override bool Load(SecretProperties secret)
    {
        ArgumentNullException.ThrowIfNull(secret);

        // Vault names are case-insensitive, so any casing names the same secret.
        return !string.Equals(secret.Name, PlatformConnectionStringSecret, StringComparison.OrdinalIgnoreCase);
    }
}

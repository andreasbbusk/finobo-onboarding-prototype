using Azure.Identity;

namespace FinoboPlatform.Api.Configuration;

/// <summary>The credential every Azure resource this host reads is reached with.</summary>
internal static class PlatformAzureCredential
{
    /// <summary>Required: neither of the two identities is system-assigned.</summary>
    private const string ManagedIdentityClientIdKey = "AZURE_CLIENT_ID";

    /// <summary>The container's managed identity in Azure, the developer's sign-in elsewhere.</summary>
    internal static DefaultAzureCredential ForHost(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var options = new DefaultAzureCredentialOptions();

        // Blank keeps the default null: an empty string is not a client id.
        if (configuration[ManagedIdentityClientIdKey]?.Trim() is { Length: > 0 } clientId)
        {
            options.ManagedIdentityClientId = clientId;
        }

        return new DefaultAzureCredential(options);
    }
}

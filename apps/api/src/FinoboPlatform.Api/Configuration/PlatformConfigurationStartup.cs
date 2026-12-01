using Azure.Security.KeyVault.Secrets;

namespace FinoboPlatform.Api.Configuration;

/// <summary>Layers Key Vault over the host and asserts a vault-backed revision is complete.</summary>
internal static class PlatformConfigurationStartup
{
    /// <summary>Assembly-name prefix that marks a registration as this platform's own.</summary>
    private const string PlatformAssemblyPrefix = "FinoboPlatform.";

    /// <summary>
    /// Vault address. The Container App supplies it as <c>KeyVault__Uri</c>; its presence
    /// is how the host tells a deployed revision from a build, a test, or a developer machine.
    /// </summary>
    internal const string VaultAddressKey = "KeyVault:Uri";

    /// <summary>
    /// Call before any other wiring: later extensions bind their sections as they run,
    /// and a section bound before the vault arrives is never re-read.
    /// </summary>
    internal static void AddPlatformConfiguration(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddPlatformConfiguration(
            vault => new SecretClient(vault, PlatformAzureCredential.ForHost(builder.Configuration)));
    }

    /// <summary>The same wiring over a caller-supplied vault client.</summary>
    /// <param name="vaultClient">Builds the client the secrets are read through.</param>
    internal static void AddPlatformConfiguration(
        this WebApplicationBuilder builder,
        Func<Uri, SecretClient> vaultClient)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(vaultClient);

        RequireNothingWiredYet(builder.Services);

        if (VaultAddress(builder) is not { } vault)
        {
            return;
        }

        // Test hosts still register the check; only the live vault source is suppressed.
        if (!builder.Environment.IsEnvironment(PlatformEnvironments.Test))
        {
            // Maps `Section--Key` onto `Section:Key`, as the library does. The vault is written under that.
            builder.Configuration.AddAzureKeyVault(vaultClient(vault), new PlatformKeyVaultSecretManager());
        }

        builder.Services.AddVaultBackedConfigurationCheck();
    }

    /// <summary>Registers the startup check without a vault, an identity, or a network.</summary>
    internal static void AddVaultBackedConfigurationCheck(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHostedService<VaultBackedConfigurationStartupCheck>();
    }

    /// <summary>
    /// Refuses once a platform type is registered: a vault added after a bind reaches nothing that
    /// bind read. It detects registrations, not eager reads.
    /// </summary>
    /// <exception cref="InvalidOperationException">Platform wiring has already run.</exception>
    private static void RequireNothingWiredYet(IServiceCollection services)
    {
        if (services.FirstOrDefault(IsPlatformRegistration) is not { } wired)
        {
            return;
        }

        throw new InvalidOperationException(
            $"{nameof(AddPlatformConfiguration)} has to run before any other platform wiring, " +
            $"and {wired.ServiceType} is already registered. Every startup extension binds its " +
            "section as it runs, so a configuration source added after one of them reaches " +
            "nothing it bound.");
    }

    private static bool IsPlatformRegistration(ServiceDescriptor descriptor) =>
        IsPlatformType(descriptor.ServiceType)
        || IsPlatformType(ImplementationType(descriptor))

        // Options registers Microsoft types over ours; the platform type is the generic argument.
        || (descriptor.ServiceType.IsConstructedGenericType
            && Array.Exists(descriptor.ServiceType.GetGenericArguments(), IsPlatformType));

    private static Type? ImplementationType(ServiceDescriptor descriptor) =>
        descriptor.IsKeyedService
            ? descriptor.KeyedImplementationType ?? descriptor.KeyedImplementationInstance?.GetType()
            : descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType();

    private static bool IsPlatformType(Type? type) =>
        type?.Assembly.GetName().Name?.StartsWith(PlatformAssemblyPrefix, StringComparison.Ordinal) == true;

    /// <summary>The vault this host reads, or <c>null</c> where it reads none.</summary>
    /// <exception cref="InvalidOperationException">The address is configured and unusable.</exception>
    private static Uri? VaultAddress(WebApplicationBuilder builder)
    {
        if (builder.Configuration[VaultAddressKey]?.Trim() is not { Length: > 0 } configured)
        {
            return null;
        }

        return Uri.TryCreate(configured, UriKind.Absolute, out var vault)
            ? vault
            : throw new InvalidOperationException(
                $"{VaultAddressKey} is not an absolute URL: '{configured}'.");
    }
}

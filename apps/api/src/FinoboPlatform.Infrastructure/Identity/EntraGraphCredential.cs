using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Azure.Identity;

namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>The certificate credential the API calls Graph with in the external tenant.</summary>
// Not the managed identity: it lives in the workforce tenant and cannot hold permissions in the external one (D148).
internal static class EntraGraphCredential
{
    /// <summary>Builds the app-only credential from the vault-held certificate.</summary>
    /// <exception cref="InvalidOperationException">The certificate is absent or not base64 PKCS#12.</exception>
    internal static ClientCertificateCredential For(EntraOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return new ClientCertificateCredential(options.TenantId, options.ClientId, Certificate(options));
    }

    // EphemeralKeySet so the private key is never written to a key store on disk. macOS cannot load a
    // PKCS#12 that way, so a developer's Mac takes the default key set instead.
    private static X509Certificate2 Certificate(EntraOptions options)
    {
        if (options.GraphCertificate?.Trim() is not { Length: > 0 } encoded)
        {
            throw new InvalidOperationException(
                $"{EntraOptions.CustomersSectionName}:{nameof(EntraOptions.GraphCertificate)} is not configured, " +
                "so this host cannot call Graph.");
        }

        try
        {
            return X509CertificateLoader.LoadPkcs12(
                Convert.FromBase64String(encoded),
                password: null,
                OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (Exception failure) when (failure is FormatException or CryptographicException)
        {
            throw new InvalidOperationException(
                $"{EntraOptions.CustomersSectionName}:{nameof(EntraOptions.GraphCertificate)} is not a base64 " +
                "PKCS#12 certificate. Key Vault publishes a certificate's PFX as a secret of the same name.",
                failure);
        }
    }
}

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FinoboPlatform.Infrastructure.Identity;
using Xunit;

namespace FinoboPlatform.UnitTests.Identity;

/// <summary>Loading the vault-held Graph certificate, and how an unusable one is reported.</summary>
public sealed class EntraGraphCredentialTests
{
    private const string CertificateKey =
        $"{EntraOptions.CustomersSectionName}:{nameof(EntraOptions.GraphCertificate)}";

    [Fact]
    public void Loads_a_base64_pkcs12_carrying_a_private_key()
    {
        var options = Configured(SelfSignedPkcs12());

        Assert.NotNull(EntraGraphCredential.For(options));
    }

    // The value is a private key; putting it in the message would leak it to logs and Sentry.
    [Theory]
    [InlineData("not base64 at all", "kodeord-og-ikke-base64")]
    [InlineData("base64 that is not a certificate", "aGVsbG8gZnJhIEZpbm9ibw==")]
    public void Names_the_configuration_key_and_never_the_value_it_could_not_read(string _, string configured)
    {
        var options = Configured(configured);

        var failure = Assert.Throws<InvalidOperationException>(() => EntraGraphCredential.For(options));

        Assert.Contains(CertificateKey, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(configured, failure.Message, StringComparison.Ordinal);
    }

    private static EntraOptions Configured(string? certificate) => new()
    {
        Instance = "https://finobostub.ciamlogin.com/",
        TenantId = "1f5b0e73-a2c4-4e08-9d6c-3a91c6f527b4",
        ClientId = "7f8ceb95-16e8-45b3-9328-e78980664fe6",
        Domain = "finobostub.onmicrosoft.com",
        NativeClientId = "07f4d424-3dd5-48ca-ba7b-61ef2764fa3a",
        GraphCertificate = certificate,
    };

    /// <summary>A throwaway certificate made here, so no key material is committed.</summary>
    private static string SelfSignedPkcs12()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=finobo-graph-credential-test",
            key,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddMinutes(5));

        return Convert.ToBase64String(certificate.Export(X509ContentType.Pkcs12));
    }
}

using System.Net;
using System.Text;
using Azure.Core.Pipeline;
using Azure.Security.KeyVault.Secrets;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Configuration;
using FinoboPlatform.Api.Database;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.ContractTests.Support.Doubles;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinoboPlatform.ContractTests.Architecture;

/// <summary>
/// When the host reaches for Key Vault. A source that exists has already dialled
/// out — the provider loads secrets while it is being added.
/// </summary>
public sealed class KeyVaultConfigurationTests
{
    private const string Staging = "Staging";
    private const string VaultAddress = "https://kv-staging-plat-finobo.vault.azure.net/";

    private const string EnvironmentConnectionString =
        "Host=psql-dev-platform-finobo.postgres.database.azure.com;Database=platform_pr7;" +
        "Username=id-dev-platform-api;SSL Mode=VerifyFull";

    // Dev's own database, where a vault copy would point a preview (D182).
    private const string VaultConnectionString =
        "Host=psql-dev-platform-finobo.postgres.database.azure.com;Database=platform;" +
        "Username=id-dev-platform-api;SSL Mode=VerifyFull";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Reads_no_vault_without_an_address(string? address)
    {
        var builder = Builder(Staging, address);

        builder.AddPlatformConfiguration();

        Assert.Empty(VaultSources(builder));
        Assert.DoesNotContain(builder.Services, IsTheStartupCheck);
    }

    [Fact]
    public void Reads_no_vault_in_the_test_environment()
    {
        var builder = Builder(PlatformEnvironments.Test, VaultAddress);

        builder.AddPlatformConfiguration();

        Assert.Empty(VaultSources(builder));
    }

    [Fact]
    public void Runs_the_startup_check_wherever_a_vault_is_configured()
    {
        // Test reads no vault; the check must still register.
        var builder = Builder(PlatformEnvironments.Test, VaultAddress);

        builder.AddPlatformConfiguration();

        Assert.Contains(builder.Services, IsTheStartupCheck);
    }

    [Fact]
    public void Reads_a_vault_secret_onto_the_option_that_binds_it()
    {
        var builder = Builder(Staging, VaultAddress);

        builder.AddPlatformConfiguration(vault => StubVault.Serving(vault, "TrustedProxy--Secret", "from-the-vault"));
        builder.AddPlatformTrustedProxy();

        using var host = builder.Build();

        Assert.Equal(
            "from-the-vault",
            host.Services.GetRequiredService<IOptions<TrustedProxyOptions>>().Value.Secret);
    }

    [Theory]
    [InlineData("ConnectionStrings--Platform")]
    [InlineData("connectionstrings--platform")]
    public void Keeps_the_environment_connection_string_over_a_vault_copy(string secretName)
    {
        var builder = BuilderWithEnvironmentConnectionString();

        builder.AddPlatformConfiguration(vault => StubVault.Serving(vault, new Dictionary<string, string>
        {
            ["TrustedProxy--Secret"] = "from-the-vault",
            [secretName] = VaultConnectionString,
        }));

        // Without this, a vault that never loaded would pass too.
        Assert.Equal("from-the-vault", builder.Configuration["TrustedProxy:Secret"]);
        Assert.Equal(EnvironmentConnectionString, PlatformConnectionString(builder));
    }

    // Detects a typed registration, not an eager read. Silent after AddPlatformLogging
    // and AddPlatformSentry. This case covers one of the eight that fire.
    [Fact]
    public void Refuses_to_run_after_other_platform_wiring()
    {
        var builder = Builder(Staging, VaultAddress);
        builder.AddPlatformTrustedProxy();

        var failure = Assert.Throws<InvalidOperationException>(builder.AddPlatformConfiguration);

        Assert.Contains(nameof(TrustedProxyOptions), failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_an_address_that_is_not_absolute()
    {
        var builder = Builder(Staging, "kv-staging-plat-finobo");

        var failure = Assert.Throws<InvalidOperationException>(builder.AddPlatformConfiguration);

        Assert.Contains(PlatformConfigurationStartup.VaultAddressKey, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_the_address_from_the_key_the_container_app_supplies()
    {
        // KeyVault__Uri is what the container app sets.
        Assert.Equal("KeyVault:Uri", PlatformConfigurationStartup.VaultAddressKey);
    }

    // Keyed first: ImplementationType throws on a keyed descriptor, and this predicate is run
    // over every registration the host has.
    private static bool IsTheStartupCheck(ServiceDescriptor descriptor) =>
        !descriptor.IsKeyedService
        && descriptor.ImplementationType == typeof(VaultBackedConfigurationStartupCheck);

    private static IEnumerable<IConfigurationSource> VaultSources(WebApplicationBuilder builder) =>
        builder.Configuration.Sources.Where(
            source => source.GetType().Namespace?.StartsWith("Azure.", StringComparison.Ordinal) == true);

    // Added before the vault, where the host's environment variables sit.
    private static WebApplicationBuilder BuilderWithEnvironmentConnectionString()
    {
        var builder = Builder(Staging, VaultAddress);
        builder.Configuration.AddInMemoryCollection(
            [KeyValuePair.Create<string, string?>("ConnectionStrings:Platform", EnvironmentConnectionString)]);

        return builder;
    }

    private static string? PlatformConnectionString(WebApplicationBuilder builder) =>
        builder.Configuration.GetConnectionString(PlatformDatabaseStartup.ConnectionStringName);

    private static WebApplicationBuilder Builder(string environment, string? vaultAddress)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environment });

        // Cleared so an exported TrustedProxy__Secret or KeyVault__Uri cannot decide the case.
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(
            [KeyValuePair.Create<string, string?>(PlatformConfigurationStartup.VaultAddressKey, vaultAddress)]);

        return builder;
    }

    /// <summary>A vault that answers its secrets from memory. A 200 needs no credential.</summary>
    private sealed class StubVault(Uri vault, IReadOnlyDictionary<string, string> secrets) : HttpMessageHandler
    {
        internal static SecretClient Serving(Uri vault, string secret, string value) =>
            Serving(vault, new Dictionary<string, string> { [secret] = value });

        internal static SecretClient Serving(Uri vault, IReadOnlyDictionary<string, string> secrets)
        {
            var options = new SecretClientOptions
            {
                Transport = new HttpClientTransport(new StubVault(vault, secrets)),
            };

            // A stub cannot be transiently unavailable; a retry would hide a wrong URL.
            options.Retry.MaxRetries = 0;

            return new SecretClient(vault, new StubCredential(), options);
        }

        // Provider load is synchronous; the base handler refuses that unless Send is overridden.
        protected override HttpResponseMessage Send(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => Respond(request);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => Task.FromResult(Respond(request));

        private HttpResponseMessage Respond(HttpRequestMessage request)
        {
            ArgumentNullException.ThrowIfNull(request);

            // `secrets` is the listing; `secrets/{name}[/{version}]` is one secret.
            var segments = request.RequestUri?.AbsolutePath.Trim('/').Split('/') ?? [];
            var body = segments.Length > 1 ? Secret(segments[1]) : Listing();

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }

        private string Listing() =>
            $$$"""{"value":[{{{string.Join(',', secrets.Keys.Select(ListingEntry))}}}],"nextLink":null}""";

        private string ListingEntry(string name) =>
            $$$"""{"id":"{{{Id(name)}}}","attributes":{"enabled":true}}""";

        private string Secret(string name) =>
            $$$"""{"id":"{{{Id(name)}}}","value":"{{{secrets[name]}}}","attributes":{"enabled":true}}""";

        private Uri Id(string name) => new(vault, $"secrets/{name}");
    }
}

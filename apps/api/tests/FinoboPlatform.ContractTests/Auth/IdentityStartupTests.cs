using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Infrastructure.Identity;
using FinoboPlatform.UnitTests.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>Identity wiring without a tenant, as <c>dotnet build</c> boots it; a half-configured one still fails fast.</summary>
public sealed class IdentityStartupTests
{
    private static readonly Dictionary<string, string?> Nothing = new(StringComparer.Ordinal);

    private static readonly Dictionary<string, string?> Configured = Tenant();

    [Fact]
    public void No_provider_is_wired_when_nothing_configures_one()
    {
        var builder = BuilderWith(Nothing);

        builder.AddPlatformIdentity();

        Assert.DoesNotContain(builder.Services, service => service.ServiceType == typeof(IIdentityProvider));
    }

    [Theory]
    [MemberData(nameof(Configurations))]
    public void The_container_is_valid_however_the_provider_is_configured(string _, bool configured)
    {
        using var provider = ValidatedContainer(configured ? Configured : Nothing);
        using var scope = provider.CreateScope();

        Assert.Throws<UnauthorizedException>(() => scope.ServiceProvider.GetRequiredService<IAuthContext>().Caller);
    }

    public static TheoryData<string, bool> Configurations => new()
    {
        { "with no provider configured", false },
        { "with a provider configured", true },
    };

    [Theory]
    [MemberData(nameof(WritableContextsAndTheirInterfaces))]
    public void The_guard_and_the_endpoint_resolve_the_same_context(Type context, Type readInterface)
    {
        using var provider = ValidatedContainer(Nothing);
        using var scope = provider.CreateScope();

        Assert.Same(
            scope.ServiceProvider.GetRequiredService(context),
            scope.ServiceProvider.GetRequiredService(readInterface));
    }

    [Theory]
    [MemberData(nameof(WritableContextsAndTheirInterfaces))]
    public void Each_request_gets_its_own_context(Type _, Type readInterface)
    {
        using var provider = ValidatedContainer(Nothing);
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        Assert.NotSame(
            first.ServiceProvider.GetRequiredService(readInterface),
            second.ServiceProvider.GetRequiredService(readInterface));
    }

    public static TheoryData<Type, Type> WritableContextsAndTheirInterfaces => new(
        from context in WritableContexts.All
        from readInterface in context.GetInterfaces()
        where readInterface.Assembly == context.Assembly
        select (context, readInterface));

    [Fact]
    public void A_configured_provider_is_wired()
    {
        var builder = BuilderWith(Configured);

        builder.AddPlatformIdentity();

        Assert.Contains(builder.Services, service => service.ServiceType == typeof(IIdentityProvider));
    }

    [Fact]
    public void A_half_configured_customer_tenant_fails_the_host()
    {
        var builder = BuilderWith(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [Key(nameof(EntraOptions.Instance))] = "https://finobocustomers.ciamlogin.com/",
        });

        Assert.Throws<InvalidOperationException>(builder.AddPlatformIdentity);
    }

    [Fact]
    public void A_development_host_without_the_graph_certificate_fails_the_host()
    {
        var builder = BuilderWith(Configured, Environments.Development);

        var failure = Assert.Throws<InvalidOperationException>(builder.AddPlatformIdentity);

        Assert.Contains($"{Key(nameof(EntraOptions.GraphCertificate))} is empty", failure.Message, StringComparison.Ordinal);
        Assert.Contains(
            "az keyvault secret show --vault-name kv-dev-plat-finobo --name Entra--Customers--GraphCertificate",
            failure.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_development_host_with_the_graph_certificate_is_wired()
    {
        // Not a certificate: nothing parses it while the host is composed.
        var settings = new Dictionary<string, string?>(Configured, StringComparer.Ordinal)
        {
            [Key(nameof(EntraOptions.GraphCertificate))] = "a-base64-pkcs12",
        };
        var builder = BuilderWith(settings, Environments.Development);

        builder.AddPlatformIdentity();

        Assert.Contains(builder.Services, service => service.ServiceType == typeof(IIdentityProvider));
    }

    [Theory]
    [InlineData(PlatformEnvironments.Test)]
    [InlineData("Production")]
    public void Only_development_requires_the_graph_certificate(string environmentName)
    {
        var builder = BuilderWith(Configured, environmentName);

        builder.AddPlatformIdentity();

        Assert.Contains(builder.Services, service => service.ServiceType == typeof(IIdentityProvider));
    }

    private static Dictionary<string, string?> Tenant() => new(StringComparer.Ordinal)
    {
        [Key(nameof(EntraOptions.Instance))] = "https://finobocustomers.ciamlogin.com/",
        [Key(nameof(EntraOptions.TenantId))] = "79ec13bb-1404-4534-974b-c2770957ec00",
        [Key(nameof(EntraOptions.ClientId))] = "7f8ceb95-16e8-45b3-9328-e78980664fe6",
        [Key(nameof(EntraOptions.Domain))] = "finobocustomers.onmicrosoft.com",
        [Key(nameof(EntraOptions.NativeClientId))] = "07f4d424-3dd5-48ca-ba7b-61ef2764fa3a",
    };

    private static string Key(string name) => $"{EntraOptions.CustomersSectionName}:{name}";

    private static WebApplicationBuilder BuilderWith(
        IDictionary<string, string?> settings,
        string environmentName = PlatformEnvironments.Test)
    {
        var builder = WebApplication.CreateSlimBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName });

        // Cleared so a local appsettings.Development.json or an exported variable cannot fill a key a case leaves out.
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(settings);

        return builder;
    }

    private static ServiceProvider ValidatedContainer(IDictionary<string, string?> settings)
    {
        var builder = BuilderWith(settings);
        builder.AddPlatformIdentity();

        return builder.Services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}

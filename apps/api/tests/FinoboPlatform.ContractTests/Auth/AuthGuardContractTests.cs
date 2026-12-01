using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>
/// The policies each endpoint requires, and that every policy they name is registered.
/// A test rather than an <c>IHostedService</c>, since build-time OpenAPI generation starts the host.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AuthGuardContractTests
{
    /// <summary>What an endpoint that requires nothing is written as.</summary>
    private const string Unguarded = "none";

    /// <summary>
    /// The policies each operation requires. Unguarded endpoints are rows too, so a requirement
    /// added to one cannot pass unnoticed.
    /// </summary>
    private static readonly string[] GuardedOperations =
    [
        // The walking skeleton, and the fallback that claims everything unmatched.
        "getHealth -> none",
        "Fallback {*path:nonfile} -> none",

        // The funnel ahead of the phone check runs on no credential and is rate limited instead:
        // otp and address, the initial lead, the bank list, the expenses estimate and the free times.
        "sendOtp -> none",
        "verifyOtp -> none",
        "searchAddress -> none",
        "enrichAddress -> none",
        "submitLead -> none",
        "listBanks -> none",
        "estimateFixedExpenses -> none",
        "getMeetingSlots -> none",

        // After the phone check, every write runs on the proof cookie the OTP step mints.
        "calculateRefinancing -> PhoneVerifiedProof",
        "acceptEconomicCheck -> PhoneVerifiedProof",
        "bookMeeting -> PhoneVerifiedProof",
    ];

    [Fact]
    public async Task Every_policy_the_application_declares_is_registered_on_a_configured_host()
    {
        var declared = await DeclaredPoliciesAsync();

        // An empty set would make the loop below pass vacuously.
        Assert.NotEmpty(declared);

        await using var host = PlatformApiHost.Start();
        var policies = host.Services.GetRequiredService<IAuthorizationPolicyProvider>();

        foreach (var policy in declared)
        {
            Assert.NotNull(await policies.GetPolicyAsync(policy));
        }
    }

    [Fact]
    public async Task No_endpoint_declares_the_same_policy_twice()
    {
        await using var host = PlatformApiHost.Start();

        var guarded = host.Endpoints
            .Select(endpoint => (endpoint.DisplayName, Policies: PoliciesOn(endpoint)))
            .Where(entry => entry.Policies.Count > 0)
            .ToList();

        Assert.NotEmpty(guarded);

        Assert.All(guarded, entry => Assert.Distinct(entry.Policies));
    }

    [Fact]
    public async Task Every_guard_a_real_endpoint_declares_is_the_one_it_should()
    {
        await using var host = PlatformApiHost.Start();

        var declared = host.Endpoints.Select(Describe).Order(StringComparer.Ordinal).ToList();

        // Assert.Equal on two empty lists passes, and this guard has to be able to
        // notice that the whole endpoint graph went away.
        Assert.NotEmpty(declared);

        Assert.Equal(GuardedOperations.Order(StringComparer.Ordinal), declared);
    }

    /// <summary>Every credential any endpoint asks for, once each.</summary>
    private static async Task<IReadOnlyList<string>> DeclaredPoliciesAsync()
    {
        await using var host = PlatformApiHost.Start();

        return [.. host.Endpoints.SelectMany(PoliciesOn).Distinct(StringComparer.Ordinal)];
    }

    private static IReadOnlyList<string> PoliciesOn(Endpoint endpoint) =>
        [.. endpoint.Metadata
            .GetOrderedMetadata<IAuthorizeData>()
            .Select(authorize => authorize.Policy)
            .OfType<string>()];

    /// <summary>One endpoint as a row of <see cref="GuardedOperations"/>.</summary>
    private static string Describe(Endpoint endpoint)
    {
        var operation = endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName
            ?? endpoint.DisplayName;

        var policies = PoliciesOn(endpoint);

        return $"{operation} -> {(policies.Count > 0 ? string.Join(", ", policies) : Unguarded)}";
    }

}

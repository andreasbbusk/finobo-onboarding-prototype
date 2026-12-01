using FinoboPlatform.Api.Auth.Requirements;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>
/// The policies each endpoint requires, and that every policy and scheme they name is registered.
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

        // auth: seven routes obtain a session and take none, eight take one. Registration and
        // reset have no session to scope to, so the flow id is the credential.
        "login -> none",
        "signup -> none",
        "signupWithInvite -> none",
        "confirmSignUp -> none",
        "verifyEmail -> none",
        "forgotPassword -> none",
        "confirmPasswordReset -> none",
        "refresh -> none",
        "me -> Authenticated",
        "signOutAll -> Authenticated",
        "updateEmail -> Authenticated",
        "confirmCurrentEmail -> Authenticated",
        "confirmEmailChange -> Authenticated",
        "updatePhone -> Authenticated",
        "confirmPhoneChange -> Authenticated",
        "updatePassword -> Authenticated",

        // person: uniform, and the only module that is.
        "getPerson -> Authenticated",
        "updatePerson -> Authenticated",
        "getConsents -> Authenticated",
        "updateConsent -> Authenticated",

        // The pre-account funnel. otp and address run ahead of any credential and are
        // rate limited instead; onboarding and booking run on the proof cookie
        // the OTP step mints.
        "sendOtp -> none",
        "verifyOtp -> none",
        "searchAddress -> none",
        "enrichAddress -> none",
        "acceptEconomicCheck -> PhoneVerifiedProof",
        "createAccount -> PhoneVerifiedProof",
        "confirmAccount -> PhoneVerifiedProof",
        "calculateRefinancing -> PhoneVerifiedProof",
        "bookMeeting -> PhoneVerifiedProof",

        // Either side of the account boundary: getResult and refinancingCalculator are the same
        // caller once they have one.
        "getResult -> Authenticated",
        "refinancingCalculator -> Authenticated",

        // A session is enough. A confirmed phone is not a gate on these routes.
        "getHousehold -> Authenticated",

        // Membership writes and the identity patch return a household snapshot. The patch
        // is mapped on the person group.
        "linkHouseholdPerson -> Authenticated",
        "unlinkHouseholdPerson -> Authenticated",
        "updateHouseholdPerson -> Authenticated",
        "getPersonEconomy -> Authenticated",
        "getPersonEconomyHistory -> Authenticated",

        // The invite lifecycle and leave. Resolve is unguarded: the mailed link lands
        // before the invitee has a session, and the token is the credential.
        "createHouseholdInvite -> Authenticated",
        "resolveHouseholdInvite -> none",
        "revokeHouseholdInvite -> Authenticated",
        "acceptHouseholdInvite -> Authenticated",
        "leaveHousehold -> Authenticated",
        "getDashboard -> Authenticated",

        // The initial lead precedes the OTP step, and the free times carry no personal data.
        // Rate limited instead.
        "submitLead -> none",
        "getMeetingSlots -> none",

        // The bank list holds no personal data and is read before the phone check.
        "listBanks -> none",

        // The estimate is arithmetic on what the request carries, asked before the phone check.
        "estimateFixedExpenses -> none",

        // Rows for stubs in Api/Modules/Stub/, which answer fixed data until the real endpoint ships, go here.
    ];

    [Fact]
    public async Task Every_policy_the_application_declares_is_registered_on_a_configured_host()
    {
        var declared = await DeclaredPoliciesAsync();

        // An empty set would make the loop below pass vacuously.
        Assert.NotEmpty(declared);

        await using var host = await AuthApiHost.StartAsync();
        var policies = host.Services.GetRequiredService<IAuthorizationPolicyProvider>();

        foreach (var policy in declared)
        {
            Assert.NotNull(await policies.GetPolicyAsync(policy));
        }
    }

    [Fact]
    public async Task Every_scheme_those_policies_name_is_registered_on_a_configured_host()
    {
        var declared = await DeclaredPoliciesAsync();

        await using var host = await AuthApiHost.StartAsync();
        var policies = host.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var schemes = host.Services.GetRequiredService<IAuthenticationSchemeProvider>();

        var named = new List<string>();
        foreach (var policy in declared)
        {
            named.AddRange((await policies.GetPolicyAsync(policy))!.AuthenticationSchemes);
        }

        // The proof policy names none, so an empty list would pass this vacuously.
        Assert.NotEmpty(named);

        foreach (var scheme in named.Distinct(StringComparer.Ordinal))
        {
            Assert.NotNull(await schemes.GetSchemeAsync(scheme));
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

        var policies = PoliciesOn(endpoint).Select(policy => Name(endpoint, policy)).ToList();

        return $"{operation} -> {(policies.Count > 0 ? string.Join(", ", policies) : Unguarded)}";
    }

    /// <summary>
    /// Includes the service token's purpose, since a token minted for one integration must never
    /// authenticate another.
    /// </summary>
    private static string Name(Endpoint endpoint, string policy) =>
        endpoint.Metadata.GetMetadata<ServiceTokenPurposeMetadata>() is { } serviceToken
            ? $"{policy}({serviceToken.Purpose})"
            : policy;
}

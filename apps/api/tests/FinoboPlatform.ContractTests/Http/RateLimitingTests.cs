using System.Globalization;
using System.Net;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.Http;

/// <summary>
/// The rate limiter: the numbers, the envelope it rejects with, and the key it
/// partitions on. Each client-IP policy is attached to a probe the suite owns, so these prove a
/// policy is enforced with its number; the account and proof policies need a credential, so they
/// are counted on their own routes. <see cref="LimitedOperations"/> is what proves a real endpoint
/// asks for each. The limiter is in-memory and per-process, so every host built here gets its own
/// counters.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class RateLimitingTests
{
    private const string ProxySecret = "test-proxy-secret";

    // Refused at binding, after both limiters, so each call is counted without running the flow.
    private const string EmptyBody = "{}";

    private const string BookMeetingPath = "/meetings/book";

    private const string ExhaustedEnvelope =
        """{"error":{"code":"too_many_requests","message":"Too many requests. Please try again shortly."}}""";

    /// <summary>
    /// Which of the application's operations opt into a limit, and into which — compared
    /// as a set, so attaching the wrong policy or forgetting one fails here rather than
    /// shipping an unlimited public route, and a limit added where none belongs fails
    /// too. <c>POST /auth/refresh</c> is not rate limited; see <c>docs/api/modules/auth.md</c>.
    /// The person module's four routes and three more of auth's are behind guards instead.
    /// </summary>
    private static readonly string[] LimitedOperations =
    [
        "enrichAddress -> addressEnrich",
        "searchAddress -> addressSearch",
        "sendOtp -> otpSend",
        "verifyOtp -> otpVerify",
        "login -> login",
        "signup -> signup",
        "signupWithInvite -> signup",
        "forgotPassword -> forgotPassword",
        "confirmSignUp -> confirmSignUp",
        "confirmPasswordReset -> confirmPasswordReset",
        "verifyEmail -> verifyEmail",
        "updateEmail -> updateEmail",
        "updatePhone -> updatePhone",
        "confirmCurrentEmail -> confirmEmailChange",
        "confirmEmailChange -> confirmEmailChange",
        "confirmPhoneChange -> confirmPhoneChange",
        "createAccount -> createAccount",
        "confirmAccount -> confirmAccount",
        "calculateRefinancing -> onboardingCalculation",
        "acceptEconomicCheck -> economicCheck",
        "submitLead -> submitLead",
        "listBanks -> listBanks",
        "estimateFixedExpenses -> estimateFixedExpenses",
        "getMeetingSlots -> meetingSlots",
        "bookMeeting -> bookMeeting",
        "resolveHouseholdInvite -> householdInviteResolve",
        "createHouseholdInvite -> householdInviteSend",

        // Behind a session, so counted per account rather than per IP.
        "refinancingCalculator -> refinancingCalculator",
    ];

    // The probes carry no session, so only the client-IP policies can be counted on them.
    public static TheoryData<string> PolicyNames()
    {
        var data = new TheoryData<string>();
        foreach (var policy in RateLimits.All.Where(policy => policy.Key == RateLimitKey.ClientIp))
        {
            data.Add(policy.Name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(PolicyNames))]
    public async Task Enforces_every_policy_at_its_own_limit(string policyName)
    {
        var policy = RateLimits.All.Single(candidate => candidate.Name == policyName);
        await using var host = await StartAsync();

        for (var attempt = 0; attempt < policy.PermitLimit; attempt++)
        {
            Assert.Equal(HttpStatusCode.OK, await HitAsync(host, policy, "198.51.100.7"));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await HitAsync(host, policy, "198.51.100.7"));
    }

    // One connection IP throughout, so the second account's allowance shows the bucket is the account's.
    [Fact]
    public async Task Counts_an_account_policy_per_signed_in_account_and_rejects_with_the_standard_429()
    {
        var policy = RateLimits.RefinancingCalculator;
        await using var host = await CalculatorsApiHost.StartAsync();

        for (var attempt = 0; attempt < policy.PermitLimit; attempt++)
        {
            Assert.Equal(HttpStatusCode.OK, await CalculateAsAsync(host, CalculatorsApiHost.AuthUserId));
        }

        using var refused = await SendCalculationAsync(host, CalculatorsApiHost.AuthUserId);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal(ExhaustedEnvelope, await refused.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.True(refused.Headers.Contains("Retry-After"));
        Assert.Equal(HttpStatusCode.OK, await CalculateAsAsync(host, Guid.NewGuid()));
        Assert.Equal(policy.PermitLimit + 1, host.Calculator.Runs.Count);
    }

    // TestServer gives every request one connection IP, so the second account's allowance shows the
    // bucket is the account's.
    [Theory]
    [InlineData("updateEmail", "PATCH", "/auth/email")]
    [InlineData("confirmEmailChange", "POST", "/auth/email/confirm")]
    public async Task Counts_an_account_policy_per_account_behind_one_ip(string policyName, string method, string path)
    {
        var policy = RateLimits.All.Single(candidate => candidate.Name == policyName);
        await using var host = await AuthApiHost.StartAsync();
        var account = Guid.NewGuid();

        for (var attempt = 0; attempt < policy.PermitLimit; attempt++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, await AsAccountAsync(host, method, path, account));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await AsAccountAsync(host, method, path, account));
        Assert.Equal(HttpStatusCode.BadRequest, await AsAccountAsync(host, method, path, Guid.NewGuid()));
    }

    [Theory]
    [InlineData("createAccount", "/onboarding/create-account")]
    [InlineData("confirmAccount", "/onboarding/confirm-account")]
    [InlineData("onboardingCalculation", "/onboarding/calculate")]
    [InlineData("economicCheck", "/onboarding/economic-check")]
    public async Task Counts_a_proof_policy_per_phone_behind_one_ip(string policyName, string path)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        await AssertCountedPerPhoneAsync(host.Client, path, PolicyNamed(policyName));
    }

    [Theory]
    [InlineData("createAccount", "/onboarding/create-account")]
    [InlineData("confirmAccount", "/onboarding/confirm-account")]
    [InlineData("onboardingCalculation", "/onboarding/calculate")]
    [InlineData("economicCheck", "/onboarding/economic-check")]
    public async Task Holds_one_ip_to_its_own_limit_across_many_proofs(string policyName, string path)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        await AssertOneIpHeldAcrossProofsAsync(host.Client, path, PolicyNamed(policyName));
    }

    [Fact]
    public async Task Counts_bookings_per_phone_behind_one_ip()
    {
        await using var host = MeetingsApiHost.Start();

        await AssertCountedPerPhoneAsync(host.Client, BookMeetingPath, RateLimits.BookMeeting);
    }

    [Fact]
    public async Task Holds_one_ip_to_its_own_booking_limit_across_many_proofs()
    {
        await using var host = MeetingsApiHost.Start();

        await AssertOneIpHeldAcrossProofsAsync(host.Client, BookMeetingPath, RateLimits.BookMeeting);
    }

    [Fact]
    public async Task Counts_two_routes_on_one_policy_separately()
    {
        const string ClientIp = "198.51.100.31";
        await using var host = await StartAsync();

        for (var attempt = 0; attempt < PlatformTestHost.SharedPolicy.PermitLimit; attempt++)
        {
            Assert.Equal(
                HttpStatusCode.OK,
                await HitPathAsync(host, PlatformTestHost.SharedPolicyProbe, ClientIp));
        }

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            await HitPathAsync(host, PlatformTestHost.SharedPolicyProbe, ClientIp));

        // Same client, same policy, a route it has not called yet.
        Assert.Equal(
            HttpStatusCode.OK,
            await HitPathAsync(host, PlatformTestHost.SecondSharedPolicyProbe, ClientIp));
    }

    [Fact]
    public async Task Returns_the_standard_429_envelope_once_the_limit_is_exceeded()
    {
        await using var host = await StartAsync();
        await ExhaustAsync(host, RateLimits.ForgotPassword, "198.51.100.7");

        using var response = await SendAsync(
            host,
            RateLimits.ForgotPassword,
            (PlatformTestHost.RemoteIpHeader, "198.51.100.7"));
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(ExhaustedEnvelope, body);
        Assert.True(response.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task Keys_on_the_forwarded_client_ip_when_the_proxy_secret_matches()
    {
        await using var host = await StartAsync();

        for (var attempt = 0; attempt < RateLimits.ForgotPassword.PermitLimit; attempt++)
        {
            Assert.Equal(HttpStatusCode.OK, await AsClientAsync(host, "203.0.113.1", ProxySecret));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await AsClientAsync(host, "203.0.113.1", ProxySecret));

        // A different forwarded IP over the same connection gets its own bucket,
        // which is what makes the first assertion about the header rather than about
        // the connection.
        Assert.Equal(HttpStatusCode.OK, await AsClientAsync(host, "203.0.113.2", ProxySecret));
    }

    [Fact]
    public async Task Ignores_the_forwarded_ip_without_a_valid_secret()
    {
        await using var host = await StartAsync();

        for (var attempt = 0; attempt <= RateLimits.ForgotPassword.PermitLimit; attempt++)
        {
            var status = await SendStatusAsync(
                host,
                RateLimits.ForgotPassword,
                (PlatformTestHost.RemoteIpHeader, $"203.0.113.{10 + attempt}"),
                (PlatformHeaders.ClientIp, "198.51.100.99"),
                (PlatformHeaders.ProxySecret, "wrong-secret"));

            Assert.Equal(HttpStatusCode.OK, status);
        }
    }

    [Fact]
    public async Task Falls_back_to_the_connection_ip_when_the_secret_is_missing()
    {
        await using var host = await StartAsync();

        for (var attempt = 0; attempt < RateLimits.ForgotPassword.PermitLimit; attempt++)
        {
            Assert.Equal(HttpStatusCode.OK, await WithoutSecretAsync(host));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await WithoutSecretAsync(host));
    }

    [Fact]
    public async Task Logs_the_rejection_without_the_key_it_partitioned_on()
    {
        const string ConnectionIp = "198.51.100.211";
        var provider = new CapturingLoggerProvider();
        await using var host = await StartAsync("Staging", provider);

        await ExhaustAsync(host, RateLimits.ForgotPassword, ConnectionIp);
        Assert.Equal(HttpStatusCode.TooManyRequests, await HitAsync(host, RateLimits.ForgotPassword, ConnectionIp));

        var line = Assert.Single(provider.Records, record => record.Category == "FinoboPlatform.Api.Http.RateLimiter");
        var flattened = $"{line.Message} {string.Join(' ', line.Fields.Select(field => $"{field.Key}={field.Value}"))}";

        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.DoesNotContain(ConnectionIp, flattened, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Logs_an_account_rejection_without_the_account_it_partitioned_on()
    {
        var provider = new CapturingLoggerProvider();
        await using var host = await CalculatorsApiHost.StartAsync(logs: provider);

        for (var attempt = 0; attempt <= RateLimits.RefinancingCalculator.PermitLimit; attempt++)
        {
            await CalculateAsAsync(host, CalculatorsApiHost.AuthUserId);
        }

        var line = Assert.Single(provider.Records, record => record.Category == "FinoboPlatform.Api.Http.RateLimiter");
        var flattened = $"{line.Message} {string.Join(' ', line.Fields.Select(field => $"{field.Key}={field.Value}"))}";

        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.DoesNotContain(CalculatorsApiHost.AuthUserId.ToString(), flattened, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Loses_a_header_set_before_a_throw()
    {
        await using var host = await StartAsync();

        using var response = await host.Client.GetAsync(
            PlatformTestHost.HeaderProbe,
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.False(response.Headers.Contains("Retry-After"));
    }

    private static Task<HttpStatusCode> AsClientAsync(PlatformTestHost host, string clientIp, string secret) =>
        SendStatusAsync(
            host,
            RateLimits.ForgotPassword,
            (PlatformTestHost.RemoteIpHeader, "198.51.100.60"),
            (PlatformHeaders.ClientIp, clientIp),
            (PlatformHeaders.ProxySecret, secret));

    private static Task<HttpStatusCode> WithoutSecretAsync(PlatformTestHost host) =>
        SendStatusAsync(
            host,
            RateLimits.ForgotPassword,
            (PlatformTestHost.RemoteIpHeader, "198.51.100.50"),
            (PlatformHeaders.ClientIp, "203.0.113.77"));

    private static async Task<HttpStatusCode> AsAccountAsync(AuthApiHost host, string method, string path, Guid accountId)
    {
        using var request = AuthApiHost.Presenting(
            new HttpMethod(method),
            path,
            SyntheticCustomers.TokenFor(accountId),
            EmptyBody);
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    private static RateLimitPolicy PolicyNamed(string name) => RateLimits.All.Single(policy => policy.Name == name);

    private static async Task AssertCountedPerPhoneAsync(HttpClient client, string path, RateLimitPolicy policy)
    {
        for (var attempt = 0; attempt < policy.PermitLimit; attempt++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, await AsPhoneAsync(client, path, Phone(0)));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await AsPhoneAsync(client, path, Phone(0)));
        Assert.Equal(HttpStatusCode.BadRequest, await AsPhoneAsync(client, path, Phone(1)));
    }

    // No number goes past its own limit, so the last refusal can only be the per-IP count.
    private static async Task AssertOneIpHeldAcrossProofsAsync(HttpClient client, string path, RateLimitPolicy policy)
    {
        var ipLimit = Assert.IsType<int>(policy.IpPermitLimit);

        for (var attempt = 0; attempt < ipLimit; attempt++)
        {
            var phone = Phone(attempt / policy.PermitLimit);
            Assert.Equal(HttpStatusCode.BadRequest, await AsPhoneAsync(client, path, phone));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await AsPhoneAsync(client, path, Phone(ipLimit)));
    }

    private static async Task<HttpStatusCode> AsPhoneAsync(HttpClient client, string path, string phone)
    {
        using var request = OnboardingApiHost.Proved(
            HttpMethod.Post,
            path,
            EmptyBody,
            ScriptedPhoneVerifiedProofReader.SignedTokenFor(phone));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    private static string Phone(int index) => string.Create(CultureInfo.InvariantCulture, $"+4520{index:D6}");

    private static async Task<HttpStatusCode> CalculateAsAsync(CalculatorsApiHost host, Guid accountId)
    {
        using var response = await SendCalculationAsync(host, accountId);
        return response.StatusCode;
    }

    private static async Task<HttpResponseMessage> SendCalculationAsync(CalculatorsApiHost host, Guid accountId)
    {
        using var request = CalculatorsApiHost.Presenting(
            HttpMethod.Post,
            CalculatorsApiHost.RefinancingCalculatorPath,
            SyntheticCustomers.TokenFor(accountId),
            RefinancingCalculatorBodies.Valid);

        return await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static Task<HttpStatusCode> HitAsync(PlatformTestHost host, RateLimitPolicy policy, string connectionIp) =>
        SendStatusAsync(host, policy, (PlatformTestHost.RemoteIpHeader, connectionIp));

    private static async Task<HttpStatusCode> HitPathAsync(PlatformTestHost host, string path, string connectionIp)
    {
        using var response = await SendToAsync(host, path, (PlatformTestHost.RemoteIpHeader, connectionIp));
        return response.StatusCode;
    }

    private static async Task ExhaustAsync(PlatformTestHost host, RateLimitPolicy policy, string connectionIp)
    {
        for (var attempt = 0; attempt < policy.PermitLimit; attempt++)
        {
            Assert.Equal(HttpStatusCode.OK, await HitAsync(host, policy, connectionIp));
        }
    }

    private static async Task<HttpStatusCode> SendStatusAsync(
        PlatformTestHost host,
        RateLimitPolicy policy,
        params (string Name, string Value)[] headers)
    {
        using var response = await SendAsync(host, policy, headers);
        return response.StatusCode;
    }

    private static Task<HttpResponseMessage> SendAsync(
        PlatformTestHost host,
        RateLimitPolicy policy,
        params (string Name, string Value)[] headers) =>
        SendToAsync(host, PlatformTestHost.LimitedProbePrefix + policy.Name, headers);

    [Fact]
    public async Task Every_limit_a_real_endpoint_declares_is_the_one_it_should()
    {
        await using var host = PlatformApiHost.Start();

        var declared = host.Endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>() is not null)
            .Select(DescribeLimit)
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert.All passes over an empty sequence, and so does Assert.Equal on two
        // empty lists — this guard has to be able to notice that the whole set went
        // away.
        Assert.NotEmpty(declared);

        Assert.Equal(LimitedOperations.Order(StringComparer.Ordinal), declared);
        Assert.All(declared, entry => Assert.Contains(
            RateLimits.All,
            policy => entry.EndsWith($"-> {policy.Name}", StringComparison.Ordinal)));
    }

    private static string DescribeLimit(Endpoint endpoint)
    {
        var operation = endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName;
        var policy = endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

        return $"{operation} -> {policy}";
    }

    private static async Task<HttpResponseMessage> SendToAsync(
        PlatformTestHost host,
        string path,
        params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);

        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        return await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Staging when a test needs log lines: the <c>Test</c> environment silences
    /// logging outright, so a capture there would prove nothing.
    /// </summary>
    private static Task<PlatformTestHost> StartAsync(
        string environmentName = "Test",
        CapturingLoggerProvider? logs = null) =>
        PlatformTestHost.StartAsync(
            new Dictionary<string, string?>
            {
                [$"{TrustedProxyOptions.SectionName}:{nameof(TrustedProxyOptions.Secret)}"] = ProxySecret,
            },
            environmentName,
            logs is null ? null : builder => builder.Logging.AddProvider(logs));
}

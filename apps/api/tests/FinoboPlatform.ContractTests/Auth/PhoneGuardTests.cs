using System.Net;
using System.Text.Json;
using FinoboPlatform.Api.Http;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.ContractTests.Support.Probes;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Proofs;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>The phone-verified proof guard and the <c>onboarding-cookies.ts</c> constants the proof chain shares.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class PhoneGuardTests
{
    private const string ProofPhone = "+4512345678";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_signed_and_unexpired_proof_reaches_the_handler_with_its_phone()
    {
        await using var host = await StartWithProofAsync(DateTimeOffset.UtcNow.AddMinutes(30));

        using var response = await GetWithCookieAsync(host, ScriptedPhoneVerifiedProofReader.SignedToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ProofPhone, await response.Content.ReadAsStringAsync(Cancellation));
    }

    [Theory]
    [MemberData(nameof(RefusedProofs))]
    public async Task A_proof_that_does_not_hold_is_403(string _, string? cookie, int expiresInMinutes)
    {
        await using var host = await StartWithProofAsync(DateTimeOffset.UtcNow.AddMinutes(expiresInMinutes));

        using var response = await GetWithCookieAsync(host, cookie);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(("forbidden", "Phone verification required"), await ErrorAsync(response));
    }

    public static TheoryData<string, string?, int> RefusedProofs => new()
    {
        { "no cookie at all", null, 30 },
        { "a cookie nothing signed", "forged", 30 },
        { "a signed cookie that has expired", ScriptedPhoneVerifiedProofReader.SignedToken, -1 },
    };

    [Fact]
    public async Task A_session_and_a_live_proof_reach_a_route_that_needs_both()
    {
        await using var host = await StartWithProofAsync(DateTimeOffset.UtcNow.AddMinutes(30));

        using var response = await GetWithSessionAsync(host, ScriptedPhoneVerifiedProofReader.SignedToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_session_without_the_proof_is_403_on_a_route_that_needs_both()
    {
        await using var host = await AuthProbeHost.StartAsync();

        using var response = await GetWithSessionAsync(host, cookie: null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(("forbidden", "Phone verification required"), await ErrorAsync(response));
    }

    // A floor an hour ahead refuses every token signed now.
    [Fact]
    public async Task A_session_below_the_floor_is_401_rather_than_403_for_the_missing_proof()
    {
        await using var host = await AuthProbeHost.StartAsync();
        host.Floor.Floor = RevocationFloor.From(DateTimeOffset.UtcNow.AddHours(1));

        using var response = await GetWithSessionAsync(host, cookie: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(("unauthorized", "Authentication required"), await ErrorAsync(response));
    }

    [Theory]
    [InlineData("ONBOARDING_PHONE_VERIFIED_COOKIE", OnboardingCookies.PhoneVerified)]
    [InlineData("ONBOARDING_OTP_CHALLENGE_COOKIE", OnboardingCookies.OtpChallenge)]
    public void Reads_the_cookie_name_the_web_tier_writes(string exportName, string value)
    {
        var declared = RepositorySources.Read(RepositorySources.OnboardingCookies);

        Assert.Contains(
            $"export const {exportName} = '{value}'",
            declared,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("OTP_CHALLENGE", OnboardingProofCodec.ChallengePurpose)]
    [InlineData("PHONE_VERIFIED", OnboardingProofCodec.VerifiedPurpose)]
    public void Signs_the_purpose_the_web_tier_declares(string memberName, string value)
    {
        var declared = RepositorySources.Read(RepositorySources.OnboardingCookies);

        Assert.Contains(
            "export const ONBOARDING_PROOF_PURPOSE = {",
            declared,
            StringComparison.Ordinal);
        // The leading spaces stop RENAMED_OTP_CHALLENGE matching too; Prettier owns that indentation
        // and `pnpm format:check` gates it.
        Assert.Contains($"  {memberName}: '{value}'", declared, StringComparison.Ordinal);
    }

    private static Task<AuthProbeHost> StartWithProofAsync(DateTimeOffset expiresAt) =>
        AuthProbeHost.StartAsync(new PhoneVerifiedProof(ProofPhone, expiresAt));

    private static async Task<HttpResponseMessage> GetWithCookieAsync(AuthProbeHost host, string? cookie)
    {
        using var request = WithProof(new HttpRequestMessage(HttpMethod.Get, AuthProbes.ProofProbe), cookie);

        return await host.Client.SendAsync(request, Cancellation);
    }

    private static async Task<HttpResponseMessage> GetWithSessionAsync(AuthProbeHost host, string? cookie)
    {
        using var request = WithProof(
            AuthProbeHost.Authenticated(HttpMethod.Get, AuthProbes.SessionAndProofProbe),
            cookie);

        return await host.Client.SendAsync(request, Cancellation);
    }

    private static HttpRequestMessage WithProof(HttpRequestMessage request, string? cookie)
    {
        if (cookie is not null)
        {
            request.Headers.TryAddWithoutValidation(
                "Cookie",
                $"{OnboardingCookies.PhoneVerified}={cookie}");
        }

        return request;
    }

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");

        return (error.GetProperty("code").GetString() ?? string.Empty,
                error.GetProperty("message").GetString() ?? string.Empty);
    }
}

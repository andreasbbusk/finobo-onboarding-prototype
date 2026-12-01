using System.Net;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Infrastructure.Identity;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FinoboPlatform.UnitTests.Identity;

/// <summary>The native-authentication client: sign-in, refresh, and unknown-address masking.</summary>
public sealed class EntraNativeAuthenticationClientTests
{
    private const string Email = "kunde@finobo.dk";

    private const string Password = "hemmeligt-kodeord";

    private static readonly Guid AccountId = Guid.Parse("8d288576-4bc3-4c92-b53b-e220667480d3");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_sign_in_walks_initiate_then_challenge_then_the_password_grant()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);
        var client = ClientFor(tenant);

        var granted = await client.SignInWithPasswordAsync(Email, Password, Cancellation);

        Assert.Null(granted.Failure);
        Assert.NotNull(granted.Value);
        Assert.Equal(AccountId, granted.Value.AccountId);
        Assert.Equal(Email, granted.Value.Username);
        Assert.Equal(
            ["oauth2/v2.0/initiate", "oauth2/v2.0/challenge", "oauth2/v2.0/token"],
            tenant.Paths);
    }

    [Fact]
    public async Task A_refresh_is_the_token_call_on_its_own()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);
        var client = ClientFor(tenant);

        var granted = await client.RefreshAsync("a-refresh-token", Cancellation);

        Assert.Null(granted.Failure);
        Assert.NotNull(granted.Value);
        Assert.Equal(["oauth2/v2.0/token"], tenant.Paths);
    }

    // Anti-enumeration: an unknown address (refused at `initiate`) and a wrong password
    // (refused at `token`) must leave the client with the same code.
    [Fact]
    public async Task An_unknown_address_and_a_wrong_password_are_refused_alike()
    {
        using var unknown = NativeAuthenticationStub.Refusing(
            "oauth2/v2.0/initiate", HttpStatusCode.BadRequest, "user_not_found");
        using var wrong = NativeAuthenticationStub.Refusing(
            "oauth2/v2.0/token", HttpStatusCode.BadRequest, "invalid_grant");

        var forUnknown = await ClientFor(unknown).SignInWithPasswordAsync(Email, Password, Cancellation);
        var forWrong = await ClientFor(wrong).SignInWithPasswordAsync(Email, Password, Cancellation);

        Assert.Equal(forWrong.Failure, forUnknown.Failure);
        Assert.Equal(IdentityErrorCodes.InvalidCredentials, forUnknown.Failure?.Code);
    }

    [Fact]
    public async Task An_unknown_address_is_refused_before_a_password_is_sent()
    {
        using var tenant = NativeAuthenticationStub.Refusing(
            "oauth2/v2.0/initiate", HttpStatusCode.BadRequest, "user_not_found");

        await ClientFor(tenant).SignInWithPasswordAsync(Email, Password, Cancellation);

        Assert.Equal(["oauth2/v2.0/initiate"], tenant.Paths);
        Assert.DoesNotContain(tenant.Bodies, body => body.Contains(Password, StringComparison.Ordinal));
    }

    // Masking a 5xx would hide a tenant outage inside the sign-in 401, so only client errors
    // are rewritten.
    [Theory]
    [InlineData("an outage", 503)]
    [InlineData("a rate limit", 429)]
    public async Task A_failure_the_classifier_escalates_keeps_its_status(string _, int status)
    {
        using var tenant = NativeAuthenticationStub.Refusing(
            "oauth2/v2.0/initiate", (HttpStatusCode)status, "whatever");

        var refused = await ClientFor(tenant).SignInWithPasswordAsync(Email, Password, Cancellation);

        Assert.Equal(status, refused.Failure?.Status);
        Assert.False(IdentityFailureClassifier.IsClientError(refused.Failure!));
    }

    [Fact]
    public async Task An_unreachable_tenant_is_a_statusless_failure_carrying_its_cause()
    {
        using var tenant = NativeAuthenticationStub.Unreachable();

        var refused = await ClientFor(tenant).SignInWithPasswordAsync(Email, Password, Cancellation);

        Assert.Null(refused.Failure?.Status);
        Assert.IsType<HttpRequestException>(refused.Failure?.Cause);
    }

    [Fact]
    public async Task A_2xx_carrying_no_session_escalates_rather_than_reading_as_a_refusal()
    {
        using var tenant = NativeAuthenticationStub.WithoutASession();

        var refused = await ClientFor(tenant).SignInWithPasswordAsync(Email, Password, Cancellation);

        Assert.NotNull(refused.Failure);
        Assert.False(IdentityFailureClassifier.IsClientError(refused.Failure!));
        Assert.Throws<BadGatewayException>(() => IdentityFailureClassifier.ThrowUnlessClientError(
            NullLogger.Instance,
            refused.Failure!,
            IdentityOperation.SignIn));
    }

    [Fact]
    public async Task The_password_grant_carries_the_scope_the_API_registration_publishes()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);

        await ClientFor(tenant).SignInWithPasswordAsync(Email, Password, Cancellation);

        Assert.Contains(
            $"scope=openid+offline_access+api%3A%2F%2F{NativeAuthenticationStub.ApiClientId}%2FFinobo.ReadWrite",
            tenant.Bodies[^1],
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_call_names_the_public_client_the_API_acts_as()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);

        await ClientFor(tenant).SignInWithPasswordAsync(Email, Password, Cancellation);

        Assert.All(
            tenant.Bodies,
            body => Assert.Contains(
                $"client_id={NativeAuthenticationStub.NativeClientId}",
                body,
                StringComparison.Ordinal));
    }

    private static EntraNativeAuthenticationClient ClientFor(NativeAuthenticationStub tenant) =>
        new EntraNativeAuthenticationClient(
            tenant.Transport,
            NativeAuthenticationStub.Options,
            TimeProvider.System);
}

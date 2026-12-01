using System.Net;
using System.Text.Json;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Infrastructure.Identity;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.Identity;

/// <summary>The hand-written registration client against a stubbed tenant.</summary>
public sealed class EntraNativeRegistrationClientTests
{
    private const string Email = "ny.kunde@finobo.dk";

    private const string Code = "12345678";

    private const string Password = "Hemmeligt-1x";

    private const string StartPath = "signup/v1.0/start";

    private const string ChallengePath = "signup/v1.0/challenge";

    private const string ContinuePath = "signup/v1.0/continue";

    private const string TokenPath = "oauth2/v2.0/token";

    private static readonly Guid AccountId = Guid.Parse("8d288576-4bc3-4c92-b53b-e220667480d3");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_start_walks_start_then_challenge_and_answers_the_handle()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);

        var opened = await ClientFor(tenant).StartAsync(Email, "Ada", "Lovelace", Cancellation);

        Assert.Null(opened.Failure);
        Assert.Equal(NativeAuthenticationStub.ContinuationToken, opened.ContinuationToken);
        Assert.Null(opened.Session);
        Assert.Equal([StartPath, ChallengePath], tenant.Paths);
    }

    [Fact]
    public async Task A_start_sends_the_names_as_directory_attributes()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);

        await ClientFor(tenant).StartAsync(Email, "Ada", "Lovelace", Cancellation);

        var attributes = JsonDocument.Parse(Form(tenant.Bodies[0])["attributes"]).RootElement;
        Assert.Equal("Ada", attributes.GetProperty("givenName").GetString());
        Assert.Equal("Lovelace", attributes.GetProperty("surname").GetString());
        Assert.Equal("Ada Lovelace", attributes.GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task A_start_sends_the_address_as_the_username()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);

        await ClientFor(tenant).StartAsync(Email, "Ada", "Lovelace", Cancellation);

        Assert.Equal(Email, Form(tenant.Bodies[0])["username"]);
    }

    [Fact]
    public async Task A_start_that_is_refused_never_asks_for_a_code()
    {
        using var tenant = NativeAuthenticationStub.Refusing(
            StartPath, HttpStatusCode.BadRequest, IdentityErrorCodes.UserAlreadyExists);

        var opened = await ClientFor(tenant).StartAsync(Email, "Ada", "Lovelace", Cancellation);

        Assert.NotNull(opened.Failure);
        Assert.Equal(IdentityErrorCodes.UserAlreadyExists, opened.Failure.Code);
        Assert.Equal([StartPath], tenant.Paths);
    }

    // Not masked: sign-up discloses existence by design, and the module reads the code to answer 409.
    [Fact]
    public async Task An_existing_address_keeps_the_providers_own_code()
    {
        using var tenant = NativeAuthenticationStub.Refusing(
            StartPath, HttpStatusCode.BadRequest, IdentityErrorCodes.UserAlreadyExists);

        var opened = await ClientFor(tenant).StartAsync(Email, "Ada", "Lovelace", Cancellation);

        Assert.Equal(IdentityErrorCodes.UserAlreadyExists, opened.Failure?.Code);
    }

    [Fact]
    public async Task A_resend_is_the_challenge_call_on_its_own()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);

        var challenged = await ClientFor(tenant).ResendCodeAsync("a-stored-handle", Cancellation);

        Assert.Null(challenged.Failure);
        Assert.Equal([ChallengePath], tenant.Paths);
        Assert.Equal("a-stored-handle", Form(tenant.Bodies[0])["continuation_token"]);
    }

    [Fact]
    public async Task A_resend_answers_the_new_handle_rather_than_the_one_it_presented()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);

        var challenged = await ClientFor(tenant).ResendCodeAsync("a-stored-handle", Cancellation);

        Assert.Equal(NativeAuthenticationStub.ContinuationToken, challenged.ContinuationToken);
    }

    [Fact]
    public async Task A_complete_that_needs_no_credential_goes_straight_to_the_token_grant()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);

        var granted = await ClientFor(tenant).CompleteAsync("a-handle", Code, Password, Cancellation);

        Assert.Null(granted.Failure);
        Assert.Equal(AccountId, granted.Session?.AccountId);
        Assert.Equal([ContinuePath, TokenPath], tenant.Paths);
    }

    [Fact]
    public async Task A_complete_supplies_the_password_the_provider_asks_for()
    {
        using var tenant = NativeAuthenticationStub.DemandingACredential(AccountId, Email);

        var granted = await ClientFor(tenant).CompleteAsync("a-handle", Code, Password, Cancellation);

        Assert.Null(granted.Failure);
        Assert.Equal([ContinuePath, ContinuePath, TokenPath], tenant.Paths);
        Assert.Equal("password", Form(tenant.Bodies[1])["grant_type"]);
        Assert.Equal(Password, Form(tenant.Bodies[1])["password"]);
    }

    [Fact]
    public async Task A_complete_sends_the_code_as_the_oob_grant()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);

        await ClientFor(tenant).CompleteAsync("a-handle", Code, Password, Cancellation);

        Assert.Equal("oob", Form(tenant.Bodies[0])["grant_type"]);
        Assert.Equal(Code, Form(tenant.Bodies[0])["oob"]);
    }

    [Fact]
    public async Task A_complete_exchanges_the_handle_for_a_session_on_the_configured_scope()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);

        await ClientFor(tenant).CompleteAsync("a-handle", Code, Password, Cancellation);

        var grant = Form(tenant.Bodies[^1]);
        Assert.Equal("continuation_token", grant["grant_type"]);
        Assert.Equal(NativeAuthenticationStub.Options.SessionScope, grant["scope"]);
    }

    [Fact]
    public async Task A_refused_code_step_is_reported_as_the_codes_own()
    {
        using var tenant = NativeAuthenticationStub.Refusing(
            ContinuePath, HttpStatusCode.BadRequest, "invalid_grant");

        var granted = await ClientFor(tenant).CompleteAsync("a-handle", Code, Password, Cancellation);

        Assert.NotNull(granted.Failure);
        Assert.True(granted.CodeRefused);
        Assert.Equal([ContinuePath], tenant.Paths);
    }

    [Fact]
    public async Task A_refused_token_grant_is_not_reported_as_the_codes()
    {
        using var tenant = NativeAuthenticationStub.Refusing(
            TokenPath, HttpStatusCode.BadRequest, "invalid_grant");

        var granted = await ClientFor(tenant).CompleteAsync("a-handle", Code, Password, Cancellation);

        Assert.NotNull(granted.Failure);
        Assert.False(granted.CodeRefused);
    }

    [Fact]
    public async Task A_credential_the_provider_then_refuses_is_not_reported_as_the_codes()
    {
        using var tenant = NativeAuthenticationStub.RefusingWithAHandle(
            ContinuePath, HttpStatusCode.BadRequest, IdentityErrorCodes.CredentialRequired);

        var granted = await ClientFor(tenant).CompleteAsync("a-handle", Code, Password, Cancellation);

        Assert.NotNull(granted.Failure);
        Assert.False(granted.CodeRefused);
        Assert.Equal([ContinuePath, ContinuePath], tenant.Paths);
    }

    [Fact]
    public async Task A_credential_demand_that_carries_no_handle_stops_without_a_second_call()
    {
        using var tenant = NativeAuthenticationStub.Refusing(
            ContinuePath, HttpStatusCode.BadRequest, IdentityErrorCodes.CredentialRequired);

        var granted = await ClientFor(tenant).CompleteAsync("a-handle", Code, Password, Cancellation);

        // A demand with nothing to continue on is not the caller's fault, so it escalates.
        Assert.Null(granted.Failure?.Status);
        Assert.Equal([ContinuePath], tenant.Paths);
    }

    [Fact]
    public async Task A_refusal_carries_the_handle_it_came_with()
    {
        using var tenant = NativeAuthenticationStub.RefusingWithAHandle(
            ContinuePath, HttpStatusCode.BadRequest, "invalid_grant");

        var granted = await ClientFor(tenant).CompleteAsync("a-handle", Code, Password, Cancellation);

        Assert.Equal(NativeAuthenticationStub.ContinuationToken, granted.ContinuationToken);
    }

    [Fact]
    public async Task An_unreachable_tenant_is_statusless_so_the_classifier_escalates_it()
    {
        using var tenant = NativeAuthenticationStub.Unreachable();

        var opened = await ClientFor(tenant).StartAsync(Email, "Ada", "Lovelace", Cancellation);

        Assert.Null(opened.Failure?.Status);
        Assert.IsType<HttpRequestException>(opened.Failure?.Cause);
    }

    [Fact]
    public async Task A_token_step_that_answers_no_session_is_statusless_too()
    {
        using var tenant = NativeAuthenticationStub.WithoutASession();

        var granted = await ClientFor(tenant).CompleteAsync("a-handle", Code, Password, Cancellation);

        Assert.NotNull(granted.Failure);
        Assert.Null(granted.Failure?.Status);
        Assert.Null(granted.Session);
    }

    [Fact]
    public async Task Every_call_presents_the_public_client_registration()
    {
        using var tenant = NativeAuthenticationStub.Issuing(AccountId, Email);

        await ClientFor(tenant).StartAsync(Email, "Ada", "Lovelace", Cancellation);
        await ClientFor(tenant).CompleteAsync("a-handle", Code, Password, Cancellation);

        Assert.NotEmpty(tenant.Bodies);
        Assert.All(
            tenant.Bodies,
            body => Assert.Equal(NativeAuthenticationStub.NativeClientId, Form(body)["client_id"]));
    }

    private static EntraNativeRegistrationClient ClientFor(NativeAuthenticationStub tenant) =>
        new(tenant.Transport, NativeAuthenticationStub.Options, TimeProvider.System);

    /// <summary>One url-encoded form body, read back as its fields.</summary>
    private static Dictionary<string, string> Form(string body) =>
        body.Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(
                pair => Uri.UnescapeDataString(pair[0]),
                pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')),
                StringComparer.Ordinal);
}

using System.Net;
using System.Text.Json;
using FinoboPlatform.Api.Modules.Auth.Requests;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Modules.Auth;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Auth;

/// <summary><c>PATCH /auth/password</c> and what each failure leaves the caller with.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AuthUpdateUserTests
{
    private const string PasswordBody = """{"password":"new-password-123","confirm":"new-password-123"}""";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Update_password_answers_200_with_the_session_it_signed_the_caller_back_in_on()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await PatchAsync(host, "/auth/password", PasswordBody);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            AuthApiHost.CallerId.ToString(),
            body.GetProperty("user").GetProperty("id").GetString());
        Assert.NotEmpty(body.GetProperty("session").GetProperty("accessToken").GetString()!);
        Assert.NotEmpty(body.GetProperty("session").GetProperty("refreshToken").GetString()!);
    }

    [Fact]
    public async Task Update_password_revokes_writes_the_password_and_raises_the_floor()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await PatchAsync(host, "/auth/password", PasswordBody);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(["RevokeSessionsAsync", "SetPasswordAsync"], host.Accounts.Calls);
        Assert.Equal(AuthApiHost.CallerId, Assert.Single(host.Accounts.Revoked));
        Assert.Equal(AuthApiHost.CallerId, Assert.Single(host.People.Floor.Raised).AccountId);
    }

    [Fact]
    public async Task The_session_update_password_returns_survives_the_floor_it_raised()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var changed = await PatchAsync(host, "/auth/password", PasswordBody);
        var session = (await BodyAsync(changed)).GetProperty("session").GetProperty("accessToken").GetString()!;

        using var afterwards = await host.Client.SendAsync(
            AuthApiHost.Presenting(HttpMethod.Post, "/auth/signout/all", session, body: null), Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, afterwards.StatusCode);
    }

    [Fact]
    public async Task Update_password_answers_401_when_the_caller_cannot_be_signed_in_again()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Identity.FailsAt = "initiate";

        using var response = await PatchAsync(host, "/auth/password", PasswordBody);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(("unauthorized", "Password updated - sign in again"), await ErrorAsync(response));
        Assert.True(await PasswordChangedAsync(response));
    }

    [Fact]
    public async Task Update_password_answers_401_saying_the_password_is_unchanged_when_the_write_is_refused()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Accounts.Failure = new IdentityFailure(400, "invalid_password");
        host.Accounts.FailingCall = "SetPasswordAsync";

        using var response = await PatchAsync(host, "/auth/password", PasswordBody);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(
            ("unauthorized", "Sign in again with your current password - it was not changed"),
            await ErrorAsync(response));
        Assert.False(await PasswordChangedAsync(response));
        Assert.Empty(host.People.Floor.Raised);
    }

    // Status and code are equal, so `details` is how a client knows which password still works.
    [Fact]
    public async Task The_two_401s_differ_only_in_the_details_the_envelope_carries()
    {
        await using var refusedWrite = await AuthApiHost.StartAsync();
        refusedWrite.Accounts.Failure = new IdentityFailure(400, "invalid_password");
        refusedWrite.Accounts.FailingCall = "SetPasswordAsync";
        await using var refusedSignIn = await AuthApiHost.StartAsync();
        refusedSignIn.Identity.FailsAt = "initiate";

        using var unchanged = await PatchAsync(refusedWrite, "/auth/password", PasswordBody);
        using var changed = await PatchAsync(refusedSignIn, "/auth/password", PasswordBody);

        Assert.Equal(unchanged.StatusCode, changed.StatusCode);
        Assert.Equal((await ErrorAsync(unchanged)).Code, (await ErrorAsync(changed)).Code);
        Assert.NotEqual(await PasswordChangedAsync(unchanged), await PasswordChangedAsync(changed));
    }

    [Fact]
    public async Task Update_password_answers_500_with_nothing_changed_when_the_revoke_is_refused()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Accounts.Failure = new IdentityFailure(400, "invalid_request");
        host.Accounts.FailingCall = "RevokeSessionsAsync";

        using var response = await PatchAsync(host, "/auth/password", PasswordBody);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(("internal_error", "Failed to update password"), await ErrorAsync(response));
        Assert.Equal(["RevokeSessionsAsync"], host.Accounts.Calls);
        Assert.Empty(host.People.Floor.Raised);
    }

    [Theory]
    [InlineData(
        "a confirmation that does not match",
        """{"password":"new-password-123","confirm":"noget-andet-456"}""")]
    [InlineData("a password under the floor", """{"password":"kort","confirm":"kort"}""")]
    public async Task A_password_change_refuses_a_body_the_contract_refuses(string _, string body)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await PatchAsync(host, "/auth/password", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Accounts.Calls);
    }

    // D155. The last row is a character the tenant allows nowhere.
    [Theory]
    [InlineData("two classes at the minimum length", "sommerfugl")]
    [InlineData("one class", "AAAAAAAAAA")]
    [InlineData("a character the tenant does not allow", "SommerfuglÆ1")]
    public async Task A_password_the_tenant_would_refuse_is_a_400_that_revokes_nothing(
        string _,
        string password)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await PatchAsync(host, "/auth/password", Typed(password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Accounts.Calls);
        Assert.Empty(host.People.Floor.Raised);
    }

    [Fact]
    public async Task A_password_over_the_tenants_ceiling_is_a_400_that_revokes_nothing()
    {
        await using var host = await AuthApiHost.StartAsync();
        var overLong = new string('a', AuthFieldRules.PasswordMaximumLength) + "B1!";

        using var response = await PatchAsync(host, "/auth/password", Typed(overLong));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Accounts.Calls);
    }

    // Proves the 400s above are the rule firing, not the route refusing every body.
    [Fact]
    public async Task A_password_at_three_classes_and_the_minimum_length_reaches_the_directory()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await PatchAsync(host, "/auth/password", Typed("Sommer1x"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["RevokeSessionsAsync", "SetPasswordAsync"], host.Accounts.Calls);
    }

    [Fact]
    public async Task A_refused_password_names_the_password_field_and_the_policy_key()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await PatchAsync(host, "/auth/password", Typed("sommerfugl"));
        var details = (await BodyAsync(response)).GetProperty("error").GetProperty("details");

        // Keyed on the wire path; the text alone would pass on a PascalCase key.
        Assert.Equal(
            AuthFieldRules.PasswordPolicyMessage,
            Reported(details, UpdatePasswordRequest.PasswordField));
    }

    [Fact]
    public async Task A_mismatched_confirmation_is_reported_against_the_confirmation_field()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await PatchAsync(
            host, "/auth/password", """{"password":"new-password-123","confirm":"noget-andet-456"}""");
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            UpdatePasswordRequest.MismatchMessage,
            Reported(body.GetProperty("error").GetProperty("details"), UpdatePasswordRequest.ConfirmField));
    }

    [Fact]
    public async Task A_password_change_answers_401_before_it_validates_the_body()
    {
        const string Body = """{"password":"kort","confirm":"andet"}""";
        await using var host = await AuthApiHost.StartAsync();

        using var refused = await host.Client.SendAsync(
            AuthApiHost.Anonymous(HttpMethod.Patch, "/auth/password", Body), Cancellation);
        using var validated = await PatchAsync(host, "/auth/password", Body);

        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, validated.StatusCode);
    }

    /// <summary>The single message reported against <paramref name="field"/>.</summary>
    private static string? Reported(JsonElement details, string field) =>
        Assert.Single(details.GetProperty(field).EnumerateArray()).GetString();

    /// <summary>The body for a password typed correctly twice.</summary>
    private static string Typed(string password) =>
        JsonSerializer.Serialize(new { password, confirm = password });

    private static async Task<bool> PasswordChangedAsync(HttpResponseMessage response)
    {
        var error = (await BodyAsync(response)).GetProperty("error");

        return error.GetProperty("details").GetProperty("passwordChanged").GetBoolean();
    }

    private static Task<HttpResponseMessage> PatchAsync(AuthApiHost host, string path, string body) =>
        host.Client.SendAsync(AuthApiHost.Authenticated(HttpMethod.Patch, path, body), Cancellation);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.Clone();
    }

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        var error = (await BodyAsync(response)).GetProperty("error");

        return (error.GetProperty("code").GetString() ?? string.Empty,
                error.GetProperty("message").GetString() ?? string.Empty);
    }
}

using System.Net;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Modules.Auth;
using Microsoft.Graph;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.IdentityModel.JsonWebTokens;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>
/// Against the real dev tenant; runs only with <c>FINOBO_ENTRA_LIVE=1</c> and an Azure login that can
/// read <c>kv-dev-plat-finobo</c>. The mailed-code tests also need <c>FINOBO_ENTRA_LIVE_MAILBOX</c>.
/// </summary>
[Collection(nameof(EntraLiveTenantTests))]
[CollectionDefinition(nameof(EntraLiveTenantTests), DisableParallelization = true)]
public sealed class EntraLiveTenantTests
{
    private const string SkipReason = "Set FINOBO_ENTRA_LIVE=1 to run the dev-tenant tests.";

    private const string MailboxSkipReason =
        "Set FINOBO_ENTRA_LIVE=1 with FINOBO_ENTRA_LIVE_MAILBOX and FINOBO_ENTRA_LIVE_CODE_FILE "
        + "to walk a registration to a real mailed code.";

    // Whole-second iat and floor need up to 2 s before a floor clears the issuance; 3 s leaves headroom.
    private static readonly TimeSpan FloorClearsIssuance = TimeSpan.FromSeconds(3);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task A_password_sign_in_reaches_the_API_as_an_accepted_customer_token()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);
        var password = NewPassword();

        var (accountId, address) = await LiveDirectory.CreateAsync(
            graph, LiveTenant.Options(certificate).Domain!, password, Cancellation);

        try
        {
            var granted = await host.Provider.SignInWithPasswordAsync(address, password, Cancellation);

            Assert.True(granted.Value is not null, $"the tenant refused the sign-in: {granted.Failure?.Code}");
            Assert.Equal(accountId, granted.Value.AccountId);
            Assert.Equal(address, granted.Value.Username);

            using var response = await host.Client.SendAsync(
                LiveEntraHost.Authenticated(HttpMethod.Get, "/auth/me", granted.Value.AccessToken),
                Cancellation);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(LiveEntraHost.PersonRowEmail, await AddressAsync(response));
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task A_refresh_rotates_the_token_it_was_given()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);
        var password = NewPassword();

        var (accountId, address) = await LiveDirectory.CreateAsync(
            graph, LiveTenant.Options(certificate).Domain!, password, Cancellation);

        try
        {
            var granted = await host.Provider.SignInWithPasswordAsync(address, password, Cancellation);
            var refreshed = await host.Provider.RefreshAsync(granted.Value!.RefreshToken, Cancellation);

            Assert.True(refreshed.Value is not null, $"the tenant refused the refresh: {refreshed.Failure?.Code}");
            Assert.NotEqual(granted.Value.RefreshToken, refreshed.Value.RefreshToken);
            Assert.Equal(accountId, refreshed.Value.AccountId);
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task Signing_out_all_revokes_the_refresh_token_the_session_carried()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);
        var password = NewPassword();

        var (accountId, address) = await LiveDirectory.CreateAsync(
            graph, LiveTenant.Options(certificate).Domain!, password, Cancellation);

        try
        {
            var granted = await host.Provider.SignInWithPasswordAsync(address, password, Cancellation);

            // A revoke truncates TokensValidFrom to the second, so a grant from that same
            // second would survive it.
            await Task.Delay(TimeSpan.FromSeconds(2), Cancellation);

            var revoked = await host.Directory.RevokeSessionsAsync(accountId, Cancellation);
            Assert.True(revoked.IsSuccess, $"the directory refused the revoke: {revoked.Failure?.Code}");

            // Lets the revoke reach the token endpoint. No retry: a refresh rotates, so a retry
            // would present a token minted after the revoke.
            await Task.Delay(TimeSpan.FromSeconds(2), Cancellation);

            var afterwards = await host.Provider.RefreshAsync(granted.Value!.RefreshToken, Cancellation);

            Assert.True(afterwards.Failure is not null, "the revoked refresh token was still accepted");
            Assert.Equal(400, afterwards.Failure?.Status);
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task An_address_the_tenant_does_not_have_is_refused_as_a_wrong_password_is()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var domain = LiveTenant.Options(certificate).Domain!;

        var unknown = await host.Provider.SignInWithPasswordAsync(
            $"{LiveDirectory.AccountPrefix}nobody-{Guid.NewGuid():N}@{domain}", NewPassword(), Cancellation);

        // The tenant answers user_not_found; the caller must not be able to tell.
        Assert.NotNull(unknown.Failure);
        Assert.Equal("invalid_credentials", unknown.Failure?.Code);
    }

    // Anti-enumeration rests on this: the refusal comes before anything is mailed.
    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task A_reset_for_an_address_the_tenant_does_not_have_is_refused_at_the_start()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var domain = LiveTenant.Options(certificate).Domain!;

        var refused = await host.Resets.StartAsync(
            $"{LiveDirectory.AccountPrefix}nobody-{Guid.NewGuid():N}@{domain}", Cancellation);

        Assert.False(refused.IsSuccess);
        Assert.Equal(400, refused.Failure?.Status);
        Assert.Equal("user_not_found", refused.Failure?.Code);
    }

    // Proves the refusal above is about the address, not a reset flow the tenant refuses outright.
    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task A_reset_for_an_address_the_tenant_holds_is_opened_and_answers_a_handle()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);

        var (accountId, address) = await LiveDirectory.CreateAsync(
            graph, LiveTenant.Options(certificate).Domain!, NewPassword(), Cancellation);

        try
        {
            var opened = await host.Resets.StartAsync(address, Cancellation);

            Assert.True(opened.IsSuccess, $"the tenant refused the reset: {opened.Failure?.Code}");
            Assert.NotEmpty(opened.ContinuationToken!);
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task A_password_the_directory_set_signs_the_customer_in()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);

        var (accountId, address) = await LiveDirectory.CreateAsync(
            graph, LiveTenant.Options(certificate).Domain!, NewPassword(), Cancellation);

        try
        {
            var replacement = NewPassword();
            var written = await host.Directory.SetPasswordAsync(accountId, replacement, Cancellation);
            Assert.True(written.IsSuccess, $"the directory refused the password: {written.Failure?.Code}");

            var granted = await host.Provider.SignInWithPasswordAsync(address, replacement, Cancellation);

            Assert.True(granted.Value is not null, $"the tenant refused the new password: {granted.Failure?.Code}");
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task The_tenant_backdates_an_issued_token_by_the_offset_the_floor_corrects_for()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);
        var password = NewPassword();

        var (accountId, address) = await LiveDirectory.CreateAsync(
            graph, LiveTenant.Options(certificate).Domain!, password, Cancellation);

        try
        {
            var before = DateTimeOffset.UtcNow;
            var granted = await host.Provider.SignInWithPasswordAsync(address, password, Cancellation);
            Assert.True(granted.Value is not null, $"the tenant refused the sign-in: {granted.Failure?.Code}");

            var token = new JsonWebToken(granted.Value.AccessToken);
            var issuedAt = new DateTimeOffset(token.IssuedAt, TimeSpan.Zero);
            var lifetime = new DateTimeOffset(token.ValidTo, TimeSpan.Zero) - issuedAt;

            // The floor is written from this machine's clock, so the corrected iat must land on it.
            var reportedLifetime = TimeSpan.FromSeconds(granted.Value.ExpiresAt!.Value
                - DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            var corrected = issuedAt + RevocationFloor.IssuanceBackdate;

            Assert.InRange(
                (lifetime - reportedLifetime).TotalSeconds,
                RevocationFloor.IssuanceBackdate.TotalSeconds - 5,
                RevocationFloor.IssuanceBackdate.TotalSeconds + 5);
            Assert.InRange(corrected, before - TimeSpan.FromSeconds(5), DateTimeOffset.UtcNow.AddSeconds(5));
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    // D138: write-then-revoke gets AADSTS50126 for up to five minutes; this order needs no wait.
    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task A_password_change_revokes_first_and_then_signs_the_caller_in_again()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);

        var (accountId, address) = await LiveDirectory.CreateAsync(
            graph, LiveTenant.Options(certificate).Domain!, NewPassword(), Cancellation);

        try
        {
            var revoked = await host.Directory.RevokeSessionsAsync(accountId, Cancellation);
            Assert.True(revoked.IsSuccess, $"the directory refused the revoke: {revoked.Failure?.Code}");

            var replacement = NewPassword();
            var written = await host.Directory.SetPasswordAsync(accountId, replacement, Cancellation);
            Assert.True(written.IsSuccess, $"the directory refused the password: {written.Failure?.Code}");

            var granted = await host.Provider.SignInWithPasswordAsync(address, replacement, Cancellation);
            Assert.True(granted.Value is not null, $"the re-sign-in was refused: {granted.Failure?.Code}");

            // A grant minted in the revoke's second would later count as revoked.
            var refreshed = await host.Provider.RefreshAsync(granted.Value.RefreshToken, Cancellation);
            Assert.True(refreshed.Value is not null, $"the fresh refresh token was refused: {refreshed.Failure?.Code}");
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task An_email_change_writes_the_new_address_to_the_accounts_identity()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);
        var domain = LiveTenant.Options(certificate).Domain!;

        var (accountId, address) = await LiveDirectory.CreateAsync(
            graph, domain, NewPassword(), Cancellation);

        try
        {
            var moved = $"{LiveDirectory.AccountPrefix}moved-{Guid.NewGuid():N}@{domain}";

            var written = await host.Directory.SetEmailAsync(accountId, moved, Cancellation);
            Assert.True(written.IsSuccess, $"the directory refused the address: {written.Failure?.Code}");

            Assert.True(
                await LiveDirectory.SignsInWithAsync(graph, accountId, moved, Cancellation),
                "the directory never read back the new address");

            // The two addresses converge at different times, so each is polled.
            Assert.True(
                await LiveDirectory.StopsListingAsync(graph, accountId, address, Cancellation),
                "the directory never stopped reading back the old address");
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task A_real_token_is_refused_by_a_floor_raised_after_it_was_issued()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);
        var password = NewPassword();

        var (accountId, address) = await LiveDirectory.CreateAsync(
            graph, LiveTenant.Options(certificate).Domain!, password, Cancellation);

        try
        {
            var granted = await host.Provider.SignInWithPasswordAsync(address, password, Cancellation);
            Assert.True(granted.Value is not null, $"the tenant refused the sign-in: {granted.Failure?.Code}");

            using var served = await host.Client.SendAsync(
                LiveEntraHost.Authenticated(HttpMethod.Get, "/auth/me", granted.Value.AccessToken),
                Cancellation);
            Assert.Equal(HttpStatusCode.OK, served.StatusCode);

            await Task.Delay(FloorClearsIssuance, Cancellation);
            host.Floor.Floor = RevocationFloor.From(DateTimeOffset.UtcNow);

            using var refused = await host.Client.SendAsync(
                LiveEntraHost.Authenticated(HttpMethod.Get, "/auth/me", granted.Value.AccessToken),
                Cancellation);

            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    // D155: a refusal only implicates the character classes if the same length with three is accepted.
    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task The_tenant_refuses_two_character_classes_and_accepts_three_at_the_same_length()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);

        var (accountId, _) = await LiveDirectory.CreateAsync(
            graph, LiveTenant.Options(certificate).Domain!, NewPassword(), Cancellation);

        try
        {
            const string TwoClasses = "sommerfu";
            const string ThreeClasses = "Sommer1x";

            Assert.Equal(AuthFieldRules.PasswordMinimumLength, TwoClasses.Length);
            Assert.Equal(AuthFieldRules.PasswordMinimumLength, ThreeClasses.Length);
            Assert.False(AuthFieldRules.MeetsPasswordPolicy(TwoClasses));
            Assert.True(AuthFieldRules.MeetsPasswordPolicy(ThreeClasses));

            var refused = await host.Directory.SetPasswordAsync(accountId, TwoClasses, Cancellation);
            var accepted = await host.Directory.SetPasswordAsync(accountId, ThreeClasses, Cancellation);

            Assert.False(refused.IsSuccess, "the tenant accepted a two-class password");
            Assert.True(accepted.IsSuccess, $"the tenant refused three classes: {accepted.Failure?.Code}");
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    /// <summary>Deletes through the product's client, so its 404 retry must cope with directory convergence.</summary>
    private static async Task DeleteAsync(LiveEntraHost host, GraphServiceClient graph, Guid accountId)
    {
        var deleted = await host.Directory.DeleteAccountAsync(accountId, CancellationToken.None);

        Assert.True(deleted.IsSuccess, $"the directory refused the delete: {deleted.Failure?.Code}");
        Assert.True(await LiveDirectory.GoneAsync(graph, accountId, CancellationToken.None));
    }

    private static string NewPassword() => $"Fb!{Guid.NewGuid():N}Aa1";

    private const string TestFirstName = "Live";

    private const string TestLastName = "Test";

    /// <summary>A person has to read an inbox and hand the code over.</summary>
    private static readonly TimeSpan CodeWait = TimeSpan.FromMinutes(8);

    private static readonly TimeSpan BetweenCodeReads = TimeSpan.FromSeconds(2);

    // The mailbox tests' cleanup rests on this lookup; a break there wastes a code a person already read.
    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task A_created_account_is_findable_by_the_address_it_signs_in_with()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);
        var domain = LiveTenant.Options(certificate).Domain!;

        var (accountId, address) = await LiveDirectory.CreateAsync(graph, domain, NewPassword(), Cancellation);

        try
        {
            Assert.True(
                await LiveDirectory.SignsInWithAsync(graph, accountId, address, Cancellation),
                "the directory never listed the address the account was created with");

            Assert.Equal(
                accountId,
                await LiveDirectory.AccountAppearsForAsync(graph, domain, address, Cancellation));

            // Without the absence half the lookup could answer the tenant's first user for any address.
            Assert.Null(await LiveDirectory.AccountForAsync(
                graph,
                domain,
                $"{LiveDirectory.AccountPrefix}{Guid.NewGuid():N}@{domain}",
                Cancellation));
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task The_directory_port_finds_an_account_by_the_address_it_signs_in_with()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);
        var domain = LiveTenant.Options(certificate).Domain!;

        var (accountId, address) = await LiveDirectory.CreateAsync(graph, domain, NewPassword(), Cancellation);

        try
        {
            var found = await host.Directory.FindAccountAsync(address, Cancellation);

            Assert.True(found.IsSuccess, $"the directory refused the lookup: {found.Failure?.Code}");
            Assert.Equal(accountId, found.AccountId);

            // Without the absence half the lookup could answer the tenant's first user for any address.
            var missing = await host.Directory.FindAccountAsync(
                $"{LiveDirectory.AccountPrefix}{Guid.NewGuid():N}@{domain}",
                Cancellation);

            Assert.True(missing.IsSuccess, $"the directory refused the lookup: {missing.Failure?.Code}");
            Assert.Null(missing.AccountId);
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    // Issued the moment the account exists, when a new object can still answer 404. Created
    // under another display name so the read-back proves the write, not the creation.
    [Fact(Skip = SkipReason, SkipUnless = nameof(LiveTenant.Enabled), SkipType = typeof(LiveTenant))]
    public async Task A_name_write_on_a_just_created_account_reads_back_as_all_three_attributes()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);
        var domain = LiveTenant.Options(certificate).Domain!;
        var name = new AccountName("Ada", "Lovelace");

        var (accountId, _) = await LiveDirectory.CreateAsync(graph, domain, NewPassword(), Cancellation);

        try
        {
            var written = await host.Directory.SetNameAsync(accountId, name, Cancellation);
            Assert.True(written.IsSuccess, $"the directory refused the name: {written.Failure?.Code}");

            Assert.True(
                await LiveDirectory.NamedAsync(graph, accountId, name, Cancellation),
                "the directory never read back the name");
        }
        finally
        {
            await DeleteAsync(host, graph, accountId);
        }
    }

    // Only reports whether the account exists at the pause: the compensation is built not to depend on it.
    [Fact(
        Skip = MailboxSkipReason,
        SkipUnless = nameof(LiveTenant.MailboxEnabled),
        SkipType = typeof(LiveTenant))]
    public async Task A_registration_paused_before_the_token_grant_reports_whether_the_account_exists()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        var domain = LiveTenant.Options(certificate).Domain!;
        var mailbox = LiveTenant.Mailbox!;
        LiveEntraHost? held = null;
        (bool Reached, Guid? AccountId) measured = (false, null);

        await using var host = await LiveEntraHost.StartAsync(
            certificate,
            async () => measured = (true, await MeasuredAsync(held!, mailbox)));

        held = host;
        var graph = LiveDirectory.GraphFor(certificate);

        // Before a person reads a code: D144 says this address keeps no account.
        if (await LiveDirectory.AccountForAsync(graph, domain, mailbox, Cancellation) is { } stale)
        {
            await DeleteAsync(host, graph, stale);
        }

        var opened = await host.Registrations.StartAsync(mailbox, TestFirstName, TestLastName, Cancellation);
        Assert.True(opened.Failure is null, $"the tenant refused the registration: {opened.Failure?.Code}");

        Guid? accountId = null;

        try
        {
            var code = await HandedOverCodeAsync();
            var granted = await host.Registrations
                .CompleteAsync(opened.ContinuationToken!, code, HiddenPassword.Generate(), Cancellation);

            accountId = measured.AccountId;

            // A seam that stopped holding the grant would leave this green and measuring nothing.
            Assert.True(measured.Reached, "the token grant was never held, so nothing was measured");

            Assert.True(granted.Failure is null, $"the tenant refused the registration: {granted.Failure?.Code}");
            Assert.NotNull(granted.Session);
            accountId = granted.Session.AccountId;

            using var response = await host.Client.SendAsync(
                LiveEntraHost.Authenticated(HttpMethod.Get, "/auth/me", granted.Session.AccessToken),
                Cancellation);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(LiveEntraHost.PersonRowEmail, await AddressAsync(response));
        }
        finally
        {
            // D144: this address never keeps an account.
            await CleanUpAsync(host, graph, domain, mailbox, accountId);
        }
    }

    /// <summary>Asserts nothing: null is equally "no account yet" and "the filter index lags".</summary>
    /// <returns>The account the directory named, or null.</returns>
    private static async Task<Guid?> MeasuredAsync(LiveEntraHost host, string mailbox)
    {
        var found = await host.Directory.FindAccountAsync(mailbox, CancellationToken.None);

        // D144 keeps the mailbox out of a transcript.
        TestContext.Current.TestOutputHelper?.WriteLine(
            "Between the password step and the token grant the directory answered: "
            + $"refused={!found.IsSuccess}, account={(found.AccountId is null ? "none" : "present")}.");

        return found.AccountId;
    }

    // A person relays the mailed code through FINOBO_ENTRA_LIVE_CODE_FILE; see docs/api/shared/entra.md.
    [Fact(
        Skip = MailboxSkipReason,
        SkipUnless = nameof(LiveTenant.MailboxEnabled),
        SkipType = typeof(LiveTenant))]
    public async Task A_registration_walked_to_a_real_code_issues_a_session_the_API_accepts()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);
        var domain = LiveTenant.Options(certificate).Domain!;
        var mailbox = LiveTenant.Mailbox!;

        // Before a person reads a code: a crashed run can leave an account, and D144 says this address keeps none.
        if (await LiveDirectory.AccountForAsync(graph, domain, mailbox, Cancellation) is { } stale)
        {
            await DeleteAsync(host, graph, stale);
        }

        var opened = await host.Registrations
            .StartAsync(mailbox, TestFirstName, TestLastName, Cancellation);

        Assert.True(opened.Failure is null, $"the tenant refused the registration: {opened.Failure?.Code}");

        // Seeds the cleanup only: the filter index lags the write, so a null proves nothing.
        Guid? accountId = await LiveDirectory.AccountForAsync(graph, domain, mailbox, Cancellation);

        try
        {
            var code = await HandedOverCodeAsync();
            var password = HiddenPassword.Generate();

            Assert.True(AuthFieldRules.MeetsPasswordPolicy(password));

            var granted = await host.Registrations
                .CompleteAsync(opened.ContinuationToken!, code, password, Cancellation);

            Assert.True(granted.Failure is null, $"the tenant refused the code step: {granted.Failure?.Code}");
            Assert.NotNull(granted.Session);
            accountId = granted.Session.AccountId;

            using var response = await host.Client.SendAsync(
                LiveEntraHost.Authenticated(HttpMethod.Get, "/auth/me", granted.Session.AccessToken),
                Cancellation);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(LiveEntraHost.PersonRowEmail, await AddressAsync(response));
        }
        finally
        {
            // D144: this address never keeps an account.
            await CleanUpAsync(host, graph, domain, mailbox, accountId);
        }
    }

    // A person relays the mailed code through FINOBO_ENTRA_LIVE_CODE_FILE; see docs/api/shared/entra.md.
    [Fact(
        Skip = MailboxSkipReason,
        SkipUnless = nameof(LiveTenant.MailboxEnabled),
        SkipType = typeof(LiveTenant))]
    public async Task A_password_reset_walked_to_a_real_code_issues_a_session_the_API_accepts()
    {
        var certificate = await LiveDirectory.CertificateAsync(Cancellation);
        await using var host = await LiveEntraHost.StartAsync(certificate);
        var graph = LiveDirectory.GraphFor(certificate);
        var domain = LiveTenant.Options(certificate).Domain!;
        var mailbox = LiveTenant.Mailbox!;

        // Before a person reads a code: a crashed run can leave an account, and D144 says this address keeps none.
        if (await LiveDirectory.AccountForAsync(graph, domain, mailbox, Cancellation) is { } stale)
        {
            await DeleteAsync(host, graph, stale);
        }

        var original = NewPassword();
        var accountId = await LiveDirectory
            .CreateForAsync(graph, domain, mailbox, original, Cancellation);

        try
        {
            await WalkTheResetAsync(host, mailbox, original, Cancellation);
        }
        finally
        {
            // D144: this address never keeps an account.
            await DeleteAsync(host, graph, accountId);
        }
    }

    private static async Task WalkTheResetAsync(
        LiveEntraHost host,
        string mailbox,
        string original,
        CancellationToken cancellationToken)
    {
        var opened = await host.Resets.StartAsync(mailbox, cancellationToken);
        Assert.True(opened.IsSuccess, $"the tenant refused the reset: {opened.Failure?.Code}");

        var code = await HandedOverCodeAsync();
        var replacement = NewPassword();
        Assert.True(AuthFieldRules.MeetsPasswordPolicy(replacement));

        var proved = await host.Resets.RedeemCodeAsync(opened.ContinuationToken!, code, cancellationToken);
        Assert.True(proved.IsSuccess, $"the tenant refused the code step: {proved.Failure?.Code}");

        var written = await host.Resets
            .SubmitPasswordAsync(proved.ContinuationToken!, replacement, cancellationToken);
        Assert.True(written.IsSuccess, $"the tenant refused the password step: {written.Failure?.Code}");

        var granted = await host.Provider.SignInWithPasswordAsync(mailbox, replacement, cancellationToken);
        Assert.True(granted.Value is not null, $"the new password was refused: {granted.Failure?.Code}");

        using var response = await host.Client.SendAsync(
            LiveEntraHost.Authenticated(HttpMethod.Get, "/auth/me", granted.Value.AccessToken),
            cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(LiveEntraHost.PersonRowEmail, await AddressAsync(response));

        // Separates a reset that landed from a sign-in that would have succeeded anyway.
        var refused = await host.Provider.SignInWithPasswordAsync(mailbox, original, cancellationToken);
        Assert.True(refused.Failure is not null, "the password the reset replaced still signed the account in");
    }

    /// <summary>The address lookup covers a flow that finished at the tenant with a failed token step.</summary>
    // The lookup swallows its own failure: thrown from a finally, it would replace the real exception.
    private static async Task CleanUpAsync(
        LiveEntraHost host,
        GraphServiceClient graph,
        string domain,
        string address,
        Guid? accountId)
    {
        if (accountId is null)
        {
            try
            {
                accountId = await LiveDirectory
                    .AccountAppearsForAsync(graph, domain, address, CancellationToken.None);
            }
            catch (ODataError)
            {
                return;
            }
        }

        if (accountId is { } created)
        {
            await DeleteAsync(host, graph, created);
        }
    }

    /// <summary>Reads the code a person writes into the file, then deletes the file.</summary>
    /// <exception cref="TimeoutException">No code arrived inside the wait.</exception>
    private static async Task<string> HandedOverCodeAsync()
    {
        var path = LiveTenant.CodeFile!;
        var handed = await Polling.UntilAsync(
            () => CodeInFileAsync(path),
            code => code is not null,
            CodeWait,
            BetweenCodeReads,
            Cancellation);

        if (handed is null)
        {
            // D144 keeps the mailbox out of a transcript.
            throw new TimeoutException(
                $"No one-time code was handed over inside {CodeWait.TotalMinutes:0} minutes.");
        }

        File.Delete(path);

        return handed;
    }

    /// <summary>The code in the file, or null while the file is missing or still blank.</summary>
    private static async Task<string?> CodeInFileAsync(string path) =>
        File.Exists(path) && (await File.ReadAllTextAsync(path, Cancellation)).Trim() is { Length: > 0 } code
            ? code
            : null;

    private static async Task<string?> AddressAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.GetProperty("user").GetProperty("email").GetString();
    }
}

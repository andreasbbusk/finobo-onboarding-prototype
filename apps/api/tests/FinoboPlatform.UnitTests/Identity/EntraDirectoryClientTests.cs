using System.Net;
using System.Text.Json;
using FinoboPlatform.Core.Identity;
using FinoboPlatform.Infrastructure.Identity;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.Identity;

/// <summary>The app-only directory calls: their convergence retries and what each failure becomes.</summary>
public sealed class EntraDirectoryClientTests
{
    private const string TenantDomain = "finobocustomerstest.onmicrosoft.com";

    private static readonly Guid AccountId = Guid.Parse("6a3f5c21-0c8e-4a2d-9f4b-6b1e5b6d2f77");

    private static readonly DateTimeOffset Start = new(2026, 9, 9, 8, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_delete_the_directory_has_not_converged_on_yet_retries_until_it_has()
    {
        using var directory = DirectoryStub.Answering(
            HttpStatusCode.NotFound,
            HttpStatusCode.NotFound,
            HttpStatusCode.NoContent);

        var deleted = await ClientFor(directory).DeleteAccountAsync(AccountId, Cancellation);

        Assert.True(deleted.IsSuccess);
        Assert.Equal(3, directory.Calls);
    }

    [Fact]
    public async Task A_delete_still_absent_past_the_window_gives_up_with_the_404()
    {
        using var directory = DirectoryStub.Answering(HttpStatusCode.NotFound);

        var deleted = await ClientFor(directory).DeleteAccountAsync(AccountId, Cancellation);

        Assert.False(deleted.IsSuccess);
        Assert.Equal(404, deleted.Failure.Status);
        Assert.Equal(DirectoryStub.RefusalCode, deleted.Failure.Code);

        // The first attempt plus one every two seconds up to the twelve-second deadline.
        Assert.Equal(7, directory.Calls);
    }

    [Fact]
    public async Task A_lookup_the_index_has_not_listed_yet_polls_until_it_names_the_account()
    {
        using var directory = DirectoryStub.Listing([null, null, AccountId.ToString()]);

        var found = await ClientFor(directory).FindAccountAsync("ny@finobo.dk", Cancellation);

        Assert.Equal(AccountId, found.AccountId);
        Assert.Equal(3, directory.Calls);
    }

    [Fact]
    public async Task A_lookup_still_unlisted_past_the_window_answers_naming_no_account()
    {
        using var directory = DirectoryStub.Listing([null]);

        var found = await ClientFor(directory).FindAccountAsync("ny@finobo.dk", Cancellation);

        Assert.True(found.IsSuccess);
        Assert.Null(found.AccountId);

        // The first read plus one every two seconds up to the twelve-second deadline.
        Assert.Equal(7, directory.Calls);
    }

    // Email.Pattern admits an apostrophe, and an unescaped one ends the OData literal early.
    [Fact]
    public async Task A_lookup_escapes_an_apostrophe_in_the_address_as_an_odata_literal()
    {
        using var directory = DirectoryStub.Listing(AccountId.ToString());

        var found = await ClientFor(directory).FindAccountAsync("o'brien@finobo.dk", Cancellation);

        Assert.Equal(AccountId, found.AccountId);
        Assert.Equal(
            $"identities/any(c:c/issuerAssignedId eq 'o''brien@finobo.dk' and c/issuer eq '{TenantDomain}')",
            FilterOf(directory.LastUri!));
    }

    [Fact]
    public async Task A_lookup_the_directory_refuses_is_answered_without_a_second_read()
    {
        using var directory = DirectoryStub.Answering(HttpStatusCode.Forbidden);

        var found = await ClientFor(directory).FindAccountAsync("ny@finobo.dk", Cancellation);

        Assert.False(found.IsSuccess);
        Assert.Equal(403, found.Failure.Status);
        Assert.Equal(1, directory.Calls);
    }

    [Fact]
    public async Task A_refusal_carries_the_status_and_the_code_the_directory_answered()
    {
        using var directory = DirectoryStub.Answering(HttpStatusCode.Forbidden);

        var written = await ClientFor(directory).SetPasswordAsync(AccountId, "Fb!nyt-kodeord1", Cancellation);

        Assert.False(written.IsSuccess);
        Assert.Equal(403, written.Failure.Status);
        Assert.Equal(DirectoryStub.RefusalCode, written.Failure.Code);
    }

    // Graph replaces the identities collection rather than merging it.
    [Fact]
    public async Task An_email_write_replaces_the_accounts_email_identity_on_the_tenant_domain()
    {
        using var directory = DirectoryStub.Answering(HttpStatusCode.NoContent);

        var written = await ClientFor(directory).SetEmailAsync(AccountId, "ny@finobo.dk", Cancellation);

        Assert.True(written.IsSuccess);

        using var sent = JsonDocument.Parse(directory.LastBody!);
        var identity = Assert.Single(sent.RootElement.GetProperty("identities").EnumerateArray());

        Assert.Equal("emailAddress", identity.GetProperty("signInType").GetString());
        Assert.Equal(TenantDomain, identity.GetProperty("issuer").GetString());
        Assert.Equal("ny@finobo.dk", identity.GetProperty("issuerAssignedId").GetString());
    }

    [Fact]
    public async Task An_email_write_the_directory_refuses_carries_its_status_and_code()
    {
        using var directory = DirectoryStub.Answering(HttpStatusCode.BadRequest);

        var written = await ClientFor(directory).SetEmailAsync(AccountId, "taget@finobo.dk", Cancellation);

        Assert.False(written.IsSuccess);
        Assert.Equal(400, written.Failure.Status);
        Assert.Equal(DirectoryStub.RefusalCode, written.Failure.Code);
    }

    [Fact]
    public async Task A_name_write_sets_the_given_name_the_surname_and_both_as_the_display_name()
    {
        using var directory = DirectoryStub.Answering(HttpStatusCode.NoContent);

        var written = await ClientFor(directory).SetNameAsync(AccountId, new AccountName("Ada", "Lovelace"), Cancellation);

        Assert.True(written.IsSuccess);

        using var sent = JsonDocument.Parse(directory.LastBody!);

        Assert.Equal("Ada", sent.RootElement.GetProperty("givenName").GetString());
        Assert.Equal("Lovelace", sent.RootElement.GetProperty("surname").GetString());
        Assert.Equal("Ada Lovelace", sent.RootElement.GetProperty("displayName").GetString());
    }

    // It runs moments after the registration created the account, which is the window a
    // just-created object answers 404 in.
    [Fact]
    public async Task A_name_write_the_directory_has_not_converged_on_yet_retries_until_it_has()
    {
        using var directory = DirectoryStub.Answering(
            HttpStatusCode.NotFound,
            HttpStatusCode.NotFound,
            HttpStatusCode.NoContent);

        var written = await ClientFor(directory).SetNameAsync(AccountId, new AccountName("Ada", "Lovelace"), Cancellation);

        Assert.True(written.IsSuccess);
        Assert.Equal(3, directory.Calls);
    }

    [Fact]
    public async Task A_name_write_the_directory_refuses_is_answered_without_a_second_attempt()
    {
        using var directory = DirectoryStub.Answering(HttpStatusCode.Forbidden);

        var written = await ClientFor(directory).SetNameAsync(AccountId, new AccountName("Ada", "Lovelace"), Cancellation);

        Assert.False(written.IsSuccess);
        Assert.Equal(403, written.Failure.Status);
        Assert.Equal(1, directory.Calls);
    }

    [Fact]
    public async Task An_unreachable_directory_is_a_statusless_failure_carrying_its_cause()
    {
        using var directory = DirectoryStub.Failing(() => new HttpRequestException("connection refused"));

        var revoked = await ClientFor(directory).RevokeSessionsAsync(AccountId, Cancellation);

        Assert.False(revoked.IsSuccess);
        Assert.Null(revoked.Failure.Status);
        Assert.IsType<HttpRequestException>(revoked.Failure.Cause);
    }

    [Fact]
    public async Task A_cancellation_the_caller_did_not_ask_for_is_a_statusless_failure_too()
    {
        using var directory = DirectoryStub.Failing(() => new OperationCanceledException("cancelled elsewhere"));

        var revoked = await ClientFor(directory).RevokeSessionsAsync(AccountId, Cancellation);

        Assert.False(revoked.IsSuccess);
        Assert.Null(revoked.Failure.Status);
        Assert.IsAssignableFrom<OperationCanceledException>(revoked.Failure.Cause);
    }

    private static string? FilterOf(Uri sent) =>
        sent.Query.TrimStart('?').Split('&')
            .Select(pair => pair.Split('=', 2))
            .Where(pair => Uri.UnescapeDataString(pair[0]) == "$filter")
            .Select(pair => Uri.UnescapeDataString(pair[1]))
            .SingleOrDefault();

    private static EntraDirectoryClient ClientFor(DirectoryStub directory) =>
        new(directory.Graph, TenantDomain, new ElapsingClock(Start));
}

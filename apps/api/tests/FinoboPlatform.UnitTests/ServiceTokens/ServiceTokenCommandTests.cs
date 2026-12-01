using System.Globalization;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Core.ServiceTokens.Administration;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using FinoboPlatform.Tools;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.ServiceTokens;

/// <summary>
/// The CLI operations the rotation runbook drives and whose flags and output it depends on: the
/// plaintext prints exactly once, and a revoke that matched nothing is an error.
/// </summary>
public sealed class ServiceTokenCommandTests
{
    private static readonly Guid TokenId = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_mints_for_the_named_purpose_and_prints_the_plaintext_once()
    {
        var repository = new RecordingServiceTokenRepository { InsertedId = TokenId };

        var printed = await RunAsync(repository, ["create", "--purpose", "hubspot_sync", "--name", "hubspot-prod"]);

        Assert.Equal(ServiceTokenPurpose.HubspotSync, repository.Inserted?.Purpose);
        Assert.Equal("hubspot-prod", repository.Inserted?.Name);
        Assert.Contains($"Created service token {TokenId} (purpose=hubspot_sync, name=hubspot-prod).", printed, StringComparison.Ordinal);
        Assert.Contains("Plaintext — shown once, copy it now:", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_prints_the_secret_that_was_actually_stored()
    {
        var repository = new RecordingServiceTokenRepository();

        var printed = await RunAsync(repository, ["create", "--purpose", "hubspot_sync", "--name", "sync"]);

        var secret = printed.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)[^1];
        Assert.Equal(repository.Inserted?.TokenHash, ServiceTokenSecret.Hash(secret));
        Assert.Equal(1, printed.Split(secret).Length - 1);
    }

    [Fact]
    public async Task Create_defaults_an_unnamed_token_the_way_the_script_does()
    {
        var repository = new RecordingServiceTokenRepository();

        await RunAsync(repository, ["create", "--purpose", "hubspot_sync"]);

        Assert.Equal("unnamed", repository.Inserted?.Name);
    }

    [Fact]
    public async Task Create_carries_an_optional_hard_expiry()
    {
        var repository = new RecordingServiceTokenRepository();

        await RunAsync(repository, ["create", "--purpose", "hubspot_sync", "--expires", "2026-12-31T23:00:00Z"]);

        Assert.Equal(
            new DateTimeOffset(2026, 12, 31, 23, 0, 0, TimeSpan.Zero),
            repository.Inserted?.ExpiresAt);
    }

    [Fact]
    public async Task Create_reads_an_expiry_without_a_zone_as_UTC()
    {
        var repository = new RecordingServiceTokenRepository();

        await RunAsync(repository, ["create", "--purpose", "hubspot_sync", "--expires", "2026-12-31T23:00:00"]);

        Assert.Equal(
            new DateTimeOffset(2026, 12, 31, 23, 0, 0, TimeSpan.Zero),
            repository.Inserted?.ExpiresAt);
    }

    [Fact]
    public async Task Create_honours_an_expiry_that_names_its_own_offset()
    {
        var repository = new RecordingServiceTokenRepository();

        await RunAsync(repository, ["create", "--purpose", "hubspot_sync", "--expires", "2026-12-31T23:00:00+02:00"]);

        Assert.Equal(
            new DateTimeOffset(2026, 12, 31, 21, 0, 0, TimeSpan.Zero),
            repository.Inserted?.ExpiresAt);
    }

    [Fact]
    public async Task Revoke_confirms_the_id_it_revoked()
    {
        var repository = new RecordingServiceTokenRepository { RevokeSucceeds = true };

        var printed = await RunAsync(repository, ["revoke", "--id", TokenId.ToString()]);

        Assert.Equal(TokenId, Assert.Single(repository.Revoked));
        Assert.Contains($"Revoked service token {TokenId}.", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Revoke_of_an_unknown_or_already_revoked_id_prints_nothing()
    {
        var repository = new RecordingServiceTokenRepository { RevokeSucceeds = false };
        var output = new StringWriter();

        await Assert.ThrowsAsync<ServiceTokenNotFoundException>(
            () => Commands(repository, output).RunAsync(["revoke", "--id", TokenId.ToString()], Cancellation));

        Assert.Equal(string.Empty, output.ToString());
    }

    [Fact]
    public async Task List_renders_a_row_per_active_token()
    {
        var repository = new RecordingServiceTokenRepository();
        repository.Active.Add(Summary("rotated", lastUsedAt: DateTimeOffset.UnixEpoch));
        repository.Active.Add(Summary("minted", lastUsedAt: null));

        var lines = (await RunAsync(repository, ["list", "--purpose", "hubspot_sync"]))
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(4, lines.Length);
        Assert.Equal(
            "id                                    name     created_at            expires_at  last_used_at",
            lines[0]);
        Assert.StartsWith(repository.Active[0].Id.ToString(), lines[2], StringComparison.Ordinal);
        Assert.EndsWith("rotated  1970-01-01 00:00:00Z  -           1970-01-01 00:00:00Z", lines[2], StringComparison.Ordinal);

        // A token that has never authenticated shows a placeholder rather than a blank cell, which a
        // reader could take for "just now".
        Assert.EndsWith("minted   1970-01-01 00:00:00Z  -           -", lines[3], StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_says_so_when_a_purpose_has_no_active_token()
    {
        var printed = await RunAsync(new RecordingServiceTokenRepository(), ["list", "--purpose", "hubspot_sync"]);

        Assert.Equal("No active service tokens for purpose hubspot_sync." + Environment.NewLine, printed);
    }

    [Theory]
    [InlineData()]
    [InlineData("status")]
    [InlineData("Create")]
    public async Task An_unknown_command_answers_with_the_usage_string(params string[] arguments)
    {
        var failure = await UsageFailureAsync(arguments);

        Assert.Equal(ServiceTokenCommands.Usage, failure.Message);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("list")]
    [InlineData("create", "--purpose", "magiclink")]
    public async Task An_operation_scoped_to_a_purpose_requires_a_valid_one(params string[] arguments)
    {
        var failure = await UsageFailureAsync(arguments);

        Assert.Equal("--purpose must be one of: hubspot_sync", failure.Message);
    }

    [Theory]
    [InlineData("revoke")]
    [InlineData("revoke", "--id", "not-a-uuid")]
    public async Task Revoke_requires_an_id(params string[] arguments)
    {
        var failure = await UsageFailureAsync(arguments);

        Assert.Equal("revoke requires --id <uuid>", failure.Message);
    }

    [Fact]
    public async Task An_unparseable_expiry_names_the_flag_rather_than_reaching_the_driver()
    {
        var failure = await UsageFailureAsync(["create", "--purpose", "hubspot_sync", "--expires", "next tuesday"]);

        Assert.Equal("--expires must be an ISO 8601 timestamp: next tuesday", failure.Message);
    }

    [Fact]
    public async Task A_trailing_flag_with_no_value_is_dropped()
    {
        var repository = new RecordingServiceTokenRepository();

        await RunAsync(repository, ["create", "--purpose", "hubspot_sync", "--name"]);

        Assert.Equal("unnamed", repository.Inserted?.Name);
    }

    [Theory]
    [InlineData("create service token", "create", "--purpose", "hubspot_sync")]
    [InlineData("revoke service token", "revoke", "--id", "00000000-0000-4000-8000-000000000001")]
    [InlineData("list service tokens", "list", "--purpose", "hubspot_sync")]
    public async Task A_store_failure_names_the_command_it_came_from(string operation, params string[] arguments)
    {
        var repository = new RecordingServiceTokenRepository
        {
            AdministrationFailure = new TimeoutException("Failed to connect to 127.0.0.1:9"),
        };

        var failure = await Assert.ThrowsAsync<ServiceTokenCommandException>(
            () => RunAsync(repository, arguments));

        Assert.Equal($"Failed to {operation}: Failed to connect to 127.0.0.1:9", failure.Message);
    }

    private static ServiceTokenSummary Summary(string name, DateTimeOffset? lastUsedAt) =>
        new(Guid.NewGuid(), name, DateTimeOffset.UnixEpoch, null, lastUsedAt);

    private static ServiceTokenCommands Commands(IServiceTokenAdministrationStore repository, TextWriter output) =>
        new(new ServiceTokenAdministration(repository), output);

    private static async Task<string> RunAsync(IServiceTokenAdministrationStore repository, string[] arguments)
    {
        var output = new StringWriter(CultureInfo.InvariantCulture);

        await Commands(repository, output).RunAsync(arguments, Cancellation);

        return output.ToString();
    }

    private static Task<ServiceTokenUsageException> UsageFailureAsync(string[] arguments) =>
        Assert.ThrowsAsync<ServiceTokenUsageException>(
            () => RunAsync(new RecordingServiceTokenRepository(), arguments));
}

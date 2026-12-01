using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using FinoboPlatform.Core.ServiceTokens.Verification;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FinoboPlatform.UnitTests.ServiceTokens;

/// <summary>
/// The verify half: hash-then-lookup, fail closed, honour the expiry, stamp on
/// success.
/// </summary>
public sealed class ServiceTokenVerifierTests
{
    private static readonly Guid TokenId = Guid.Parse("00000000-0000-4000-8000-000000000001");

    /// <summary>Stands in for a minted secret; only its hash is ever used.</summary>
    private const string DatabaseToken = "db-minted-token";

    /// <summary>
    /// The plaintext the schema runner's development seed provisions. It has no standing of
    /// its own — only the row it hashes to does.
    /// </summary>
    private const string SeededLocalDevToken = "test-service-token";

    private static readonly DateTimeOffset Now = new(2026, 8, 23, 10, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Accepts_an_active_token_looking_it_up_by_hash_and_never_by_plaintext()
    {
        var repository = Holding();

        Assert.True(await VerifierOver(repository).VerifyAsync(ServiceTokenPurpose.HubspotSync, DatabaseToken, Cancellation));

        var lookup = Assert.Single(repository.Lookups);
        Assert.Equal(ServiceTokenPurpose.HubspotSync, lookup.Purpose);
        Assert.Equal(ServiceTokenSecret.Hash(DatabaseToken), lookup.Hash);
        Assert.DoesNotContain(DatabaseToken, lookup.Hash, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stamps_last_used_at_so_a_rotation_can_confirm_the_caller_moved_over()
    {
        var repository = Holding();

        await VerifierOver(repository).VerifyAsync(ServiceTokenPurpose.HubspotSync, DatabaseToken, Cancellation);

        Assert.Equal(TokenId, Assert.Single(repository.Stamps));
    }

    [Fact]
    public async Task Still_authenticates_when_the_last_used_at_stamp_fails()
    {
        var repository = Holding();
        repository.StampFailure = new InvalidOperationException("db down");
        var log = new RecordingLogger<ServiceTokenVerifier>();

        Assert.True(await VerifierOver(repository, log).VerifyAsync(ServiceTokenPurpose.HubspotSync, DatabaseToken, Cancellation));

        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(TokenId, entry.Fields["TokenId"]);
    }

    [Fact]
    public async Task Waits_for_the_stamp_rather_than_firing_it_and_forgetting()
    {
        var repository = Holding();
        var gate = new TaskCompletionSource();
        repository.HoldStampUntil(gate.Task);

        var verifying = VerifierOver(repository)
            .VerifyAsync(ServiceTokenPurpose.HubspotSync, DatabaseToken, Cancellation);

        Assert.False(verifying.IsCompleted);
        Assert.Empty(repository.Stamps);

        gate.SetResult();

        Assert.True(await verifying);
        Assert.Equal(TokenId, Assert.Single(repository.Stamps));
    }

    [Fact]
    public async Task Accepts_a_token_whose_expiry_is_still_in_the_future()
    {
        var repository = Holding(Now.AddMinutes(1));

        Assert.True(await VerifierOver(repository).VerifyAsync(ServiceTokenPurpose.HubspotSync, DatabaseToken, Cancellation));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task Rejects_an_expired_token_without_stamping_it(int minutesFromNow)
    {
        var repository = Holding(Now.AddMinutes(minutesFromNow));

        Assert.False(await VerifierOver(repository).VerifyAsync(ServiceTokenPurpose.HubspotSync, DatabaseToken, Cancellation));
        Assert.Empty(repository.Stamps);
    }

    [Fact]
    public async Task Rejects_when_no_active_row_matches()
    {
        var repository = new RecordingServiceTokenRepository();

        Assert.False(await VerifierOver(repository).VerifyAsync(ServiceTokenPurpose.HubspotSync, DatabaseToken, Cancellation));
        Assert.Empty(repository.Stamps);
    }

    [Fact]
    public async Task Fails_closed_on_a_lookup_error_logging_without_the_secret()
    {
        var repository = Holding();
        repository.LookupFailure = new InvalidOperationException("db down");
        var log = new RecordingLogger<ServiceTokenVerifier>();

        Assert.False(await VerifierOver(repository, log).VerifyAsync(ServiceTokenPurpose.HubspotSync, DatabaseToken, Cancellation));

        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal("hubspot_sync", entry.Fields["Purpose"]);
        Assert.DoesNotContain(DatabaseToken, entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ServiceTokenSecret.Hash(DatabaseToken), entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_closed_when_a_lookup_is_cancelled_without_the_caller_asking()
    {
        var repository = Holding();
        repository.LookupFailure = new TaskCanceledException("Exception while reading from stream");
        var log = new RecordingLogger<ServiceTokenVerifier>();

        Assert.False(await VerifierOver(repository, log).VerifyAsync(ServiceTokenPurpose.HubspotSync, DatabaseToken, Cancellation));

        Assert.Equal(LogLevel.Error, Assert.Single(log.Entries).Level);
    }

    [Fact]
    public async Task Propagates_a_lookup_cancellation_the_caller_did_ask_for()
    {
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();
        var repository = Holding();
        repository.LookupFailure = new OperationCanceledException(caller.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => VerifierOver(repository).VerifyAsync(ServiceTokenPurpose.HubspotSync, DatabaseToken, caller.Token));
    }

    [Fact]
    public async Task Still_authenticates_when_the_stamp_is_cancelled_without_the_caller_asking()
    {
        var repository = Holding();
        repository.StampFailure = new TaskCanceledException("Exception while reading from stream");
        var log = new RecordingLogger<ServiceTokenVerifier>();

        Assert.True(await VerifierOver(repository, log).VerifyAsync(ServiceTokenPurpose.HubspotSync, DatabaseToken, Cancellation));

        Assert.Equal(LogLevel.Warning, Assert.Single(log.Entries).Level);
    }

    [Fact]
    public async Task Gives_the_seeded_dev_token_no_standing_of_its_own()
    {
        var repository = new RecordingServiceTokenRepository();

        Assert.False(await VerifierOver(repository).VerifyAsync(ServiceTokenPurpose.HubspotSync, SeededLocalDevToken, Cancellation));
    }

    private static RecordingServiceTokenRepository Holding(DateTimeOffset? expiresAt = null) =>
        new RecordingServiceTokenRepository()
            .Holding(ServiceTokenPurpose.HubspotSync, DatabaseToken, TokenId, expiresAt);

    private static ServiceTokenVerifier VerifierOver(
        IServiceTokenVerificationStore repository,
        ILogger<ServiceTokenVerifier>? logger = null) =>
        new(repository, new FixedClock(Now), logger ?? NullLogger<ServiceTokenVerifier>.Instance);
}

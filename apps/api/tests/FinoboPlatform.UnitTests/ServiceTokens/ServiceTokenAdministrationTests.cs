using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Core.ServiceTokens.Administration;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.Infrastructure.Persistence.ServiceTokens;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.UnitTests.ServiceTokens;

/// <summary>
/// The create and revoke half of the token lifecycle: the plaintext never reaches the
/// database, and a revoke that matched no row is an error rather than a confirmation.
/// </summary>
public sealed class ServiceTokenAdministrationTests
{
    private static readonly Guid TokenId = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Persists_only_the_hash_and_returns_the_plaintext_once()
    {
        var repository = new RecordingServiceTokenRepository { InsertedId = TokenId };

        var minted = await new ServiceTokenAdministration(repository)
            .CreateAsync(ServiceTokenPurpose.HubspotSync, "hubspot-prod", null, Cancellation);

        Assert.Equal(TokenId, minted.Id);
        Assert.Equal(
            new ServiceTokenRegistration(
                ServiceTokenPurpose.HubspotSync,
                "hubspot-prod",
                ServiceTokenSecret.Hash(minted.Token),
                null),
            repository.Inserted);
        Assert.DoesNotContain(minted.Token, repository.Inserted?.TokenHash, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Carries_an_optional_hard_expiry_through_to_the_row()
    {
        var expiresAt = new DateTimeOffset(2026, 12, 31, 23, 0, 0, TimeSpan.Zero);
        var repository = new RecordingServiceTokenRepository();

        await new ServiceTokenAdministration(repository)
            .CreateAsync(ServiceTokenPurpose.HubspotSync, "rotating", expiresAt, Cancellation);

        Assert.Equal(expiresAt, repository.Inserted?.ExpiresAt);
    }

    [Fact]
    public async Task Mints_a_distinct_secret_per_call()
    {
        var administration = new ServiceTokenAdministration(new RecordingServiceTokenRepository());

        var first = await administration.CreateAsync(ServiceTokenPurpose.HubspotSync, "a", null, Cancellation);
        var second = await administration.CreateAsync(ServiceTokenPurpose.HubspotSync, "b", null, Cancellation);

        Assert.NotEqual(first.Token, second.Token);
    }

    [Fact]
    public async Task Resolves_when_a_row_was_revoked()
    {
        var repository = new RecordingServiceTokenRepository { RevokeSucceeds = true };

        await new ServiceTokenAdministration(repository).RevokeAsync(TokenId, Cancellation);

        Assert.Equal(TokenId, Assert.Single(repository.Revoked));
    }

    [Fact]
    public async Task Throws_when_no_row_matched_an_unknown_or_already_revoked_id()
    {
        var repository = new RecordingServiceTokenRepository { RevokeSucceeds = false };

        var failure = await Assert.ThrowsAsync<ServiceTokenNotFoundException>(
            () => new ServiceTokenAdministration(repository).RevokeAsync(TokenId, Cancellation));

        Assert.Equal($"Service token not found or already revoked: {TokenId}", failure.Message);
    }

    [Fact]
    public async Task Lets_a_repository_failure_through_unchanged()
    {
        var repository = new FailingRepository();

        await Assert.ThrowsAsync<TimeoutException>(
            () => new ServiceTokenAdministration(repository).RevokeAsync(TokenId, Cancellation));
    }

    [Fact]
    public async Task Lists_the_active_tokens_for_a_purpose()
    {
        var repository = new RecordingServiceTokenRepository();
        repository.Active.Add(new ServiceTokenSummary(TokenId, "local-dev", DateTimeOffset.UnixEpoch, null, null));

        var listed = await new ServiceTokenAdministration(repository)
            .ListActiveAsync(ServiceTokenPurpose.HubspotSync, Cancellation);

        Assert.Equal("local-dev", Assert.Single(listed).Name);
    }

    [Fact]
    public void Persistence_binds_the_verification_store_and_never_the_administration_one()
    {
        var services = new ServiceCollection()
            .AddPlatformPersistence("Host=db;Database=postgres;Username=finobo_app", ScopeTripwire.Disarmed);

        Assert.Contains(services, service => service.ServiceType == typeof(IServiceTokenVerificationStore));
        Assert.DoesNotContain(services, service => service.ServiceType == typeof(IServiceTokenAdministrationStore));
        Assert.DoesNotContain(services, service => service.ServiceType == typeof(ServiceTokenAdministration));
    }

    [Fact]
    public void The_administration_call_binds_the_store_and_the_service()
    {
        var services = new ServiceCollection()
            .AddPlatformPersistence("Host=db;Database=postgres;Username=finobo_app", ScopeTripwire.Armed)
            .AddServiceTokenAdministration();

        Assert.Contains(services, service => service.ServiceType == typeof(IServiceTokenAdministrationStore));
        Assert.Contains(services, service => service.ServiceType == typeof(ServiceTokenAdministration));
    }

    /// <summary>A store that fails every call the way an unreachable database does.</summary>
    private sealed class FailingRepository : IServiceTokenAdministrationStore
    {
        /// <summary>Never inserts.</summary>
        /// <exception cref="TimeoutException">Always.</exception>
        public Task<Guid> InsertAsync(
            ServiceTokenRegistration registration,
            CancellationToken cancellationToken) => throw new TimeoutException();

        /// <summary>Never revokes.</summary>
        /// <exception cref="TimeoutException">Always.</exception>
        public Task<bool> RevokeAsync(Guid tokenId, CancellationToken cancellationToken) =>
            throw new TimeoutException();

        /// <summary>Never lists.</summary>
        /// <exception cref="TimeoutException">Always.</exception>
        public Task<IReadOnlyList<ServiceTokenSummary>> ListActiveAsync(
            ServiceTokenPurpose purpose,
            CancellationToken cancellationToken) => throw new TimeoutException();
    }
}

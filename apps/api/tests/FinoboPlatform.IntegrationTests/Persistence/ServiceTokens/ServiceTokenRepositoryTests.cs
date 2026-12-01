using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Core.ServiceTokens.Administration;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence.ServiceTokens;

/// <summary>
/// <c>platform.service_token</c> against Postgres: the guard's hash lookup, the CLI's two writes and
/// the purpose constraint. Every call runs with no ambient scope, so a repository that forgot to open
/// its <c>service_role</c> scope fails with <c>42501</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class ServiceTokenRepositoryTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_active_token_is_found_by_the_hash_of_its_secret()
    {
        var secret = NewSecret();
        var tokenId = await MintAsync(ServiceTokenPurpose.HubspotSync, "found-by-hash", secret);

        var active = await VerifyingAsync(store => store.FindActiveByHashAsync(
            ServiceTokenPurpose.HubspotSync,
            ServiceTokenSecret.Hash(secret),
            Cancellation));

        Assert.Equal(tokenId, active?.Id);
        Assert.Null(active?.ExpiresAt);
    }

    [Fact]
    public async Task An_unknown_hash_finds_nothing()
    {
        var active = await VerifyingAsync(store => store.FindActiveByHashAsync(
            ServiceTokenPurpose.HubspotSync,
            ServiceTokenSecret.Hash(NewSecret()),
            Cancellation));

        Assert.Null(active);
    }

    [Fact]
    public async Task A_database_failure_is_sanitized()
    {
        var failure = await database.WithoutSelectAsync(
            "platform.service_token",
            "service_role",
            () => Assert.ThrowsAsync<InternalErrorException>(() => VerifyingAsync(store =>
                store.FindActiveByHashAsync(
                    ServiceTokenPurpose.HubspotSync,
                    ServiceTokenSecret.Hash(NewSecret()),
                    Cancellation))));

        Assert.Equal("Failed to access service tokens", failure.Message);
        Assert.Equal("42501", Assert.IsType<PostgresException>(failure.InnerException).SqlState);
    }

    [Fact]
    public async Task An_expiry_round_trips_as_the_instant_it_was_written_with()
    {
        var expiresAt = new DateTimeOffset(2027, 3, 4, 5, 6, 7, TimeSpan.Zero);
        var secret = NewSecret();
        await MintAsync(ServiceTokenPurpose.HubspotSync, "expiring", secret, expiresAt);

        var active = await VerifyingAsync(store => store.FindActiveByHashAsync(
            ServiceTokenPurpose.HubspotSync,
            ServiceTokenSecret.Hash(secret),
            Cancellation));

        Assert.Equal(expiresAt, active?.ExpiresAt);
    }

    [Fact]
    public async Task A_revoked_token_is_no_longer_found()
    {
        var secret = NewSecret();
        var tokenId = await MintAsync(ServiceTokenPurpose.HubspotSync, "revoked", secret);

        Assert.True(await AdministeringAsync(store => store.RevokeAsync(tokenId, Cancellation)));

        var active = await VerifyingAsync(store => store.FindActiveByHashAsync(
            ServiceTokenPurpose.HubspotSync,
            ServiceTokenSecret.Hash(secret),
            Cancellation));

        Assert.Null(active);
    }

    [Fact]
    public async Task Revoking_an_unknown_or_already_revoked_id_answers_false()
    {
        var tokenId = await MintAsync(ServiceTokenPurpose.HubspotSync, "revoked-twice", NewSecret());

        Assert.True(await AdministeringAsync(store => store.RevokeAsync(tokenId, Cancellation)));
        Assert.False(await AdministeringAsync(store => store.RevokeAsync(tokenId, Cancellation)));
        Assert.False(await AdministeringAsync(store => store.RevokeAsync(Guid.NewGuid(), Cancellation)));
    }

    [Fact]
    public async Task A_stamp_lands_on_the_row_the_guard_accepted()
    {
        var before = DateTimeOffset.UtcNow;
        var secret = NewSecret();
        var tokenId = await MintAsync(ServiceTokenPurpose.HubspotSync, "stamped", secret);

        await VerifyingAsync(async store =>
        {
            await store.TouchLastUsedAsync(tokenId, Cancellation);

            return true;
        });

        var stamped = await ActiveAsync(ServiceTokenPurpose.HubspotSync, tokenId);
        Assert.NotNull(stamped.LastUsedAt);
        Assert.InRange(stamped.LastUsedAt.Value, before, DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Listing_shows_the_active_tokens_newest_first()
    {
        var older = await MintAsync(ServiceTokenPurpose.HubspotSync, "listed-older", NewSecret());
        var newer = await MintAsync(ServiceTokenPurpose.HubspotSync, "listed-newer", NewSecret());
        var gone = await MintAsync(ServiceTokenPurpose.HubspotSync, "listed-revoked", NewSecret());
        await AdministeringAsync(store => store.RevokeAsync(gone, Cancellation));

        var listed = await AdministeringAsync(store =>
            store.ListActiveAsync(ServiceTokenPurpose.HubspotSync, Cancellation));

        Assert.NotEmpty(listed);
        Assert.Contains(listed, row => row.Id == older);
        Assert.Contains(listed, row => row.Id == newer);
        Assert.DoesNotContain(listed, row => row.Id == gone);
        Assert.Equal([.. listed.OrderByDescending(row => row.CreatedAt).Select(row => row.CreatedAt)],
            [.. listed.Select(row => row.CreatedAt)]);
    }

    [Fact]
    public async Task Listing_carries_the_label_the_runbook_reads()
    {
        var tokenId = await MintAsync(ServiceTokenPurpose.HubspotSync, "hubspot-prod-2026-08", NewSecret());

        var listed = await AdministeringAsync(store =>
            store.ListActiveAsync(ServiceTokenPurpose.HubspotSync, Cancellation));

        Assert.Equal("hubspot-prod-2026-08", Assert.Single(listed, row => row.Id == tokenId).Name);
    }

    [Fact]
    public async Task Every_purpose_the_enum_carries_is_one_the_constraint_allows()
    {
        Assert.NotEmpty(ServiceTokenPurposes.All);

        foreach (var purpose in ServiceTokenPurposes.All)
        {
            var tokenId = await MintAsync(purpose, $"constraint-{purpose.WireValue()}", NewSecret());

            Assert.NotEqual(Guid.Empty, tokenId);
        }
    }

    [Fact]
    public async Task The_constraint_refuses_a_purpose_the_enum_does_not_carry()
    {
        var refusal = await Assert.ThrowsAsync<DbUpdateException>(() => database.AddAsServiceRole(
            context => context.ServiceTokens.Add(new ServiceToken
            {
                Name = "unknown-purpose",
                Purpose = "not_a_purpose",
                TokenHash = ServiceTokenSecret.Hash(NewSecret()),
            }),
            Cancellation));

        var postgres = Assert.IsType<PostgresException>(refusal.InnerException);
        Assert.Equal("23514", postgres.SqlState);
        Assert.Equal("service_token_purpose_chk", postgres.ConstraintName);
    }

    [Fact]
    public async Task Only_the_hash_of_a_secret_reaches_the_column()
    {
        var secret = NewSecret();
        var tokenId = await MintAsync(ServiceTokenPurpose.HubspotSync, "hash-only", secret);

        var stored = await database.QueryAsServiceRole(services => services.Context().ServiceTokens
            .AsNoTracking()
            .Where(token => token.Id == tokenId)
            .Select(token => token.TokenHash)
            .SingleAsync(Cancellation));

        Assert.Equal(ServiceTokenSecret.Hash(secret), stored);
        Assert.NotEqual(secret, stored);
    }

    private static string NewSecret() => ServiceTokenSecret.Generate();

    private Task<Guid> MintAsync(
        ServiceTokenPurpose purpose,
        string name,
        string secret,
        DateTimeOffset? expiresAt = null) =>
        AdministeringAsync(store => store.InsertAsync(
            new ServiceTokenRegistration(purpose, name, ServiceTokenSecret.Hash(secret), expiresAt),
            Cancellation));

    private async Task<ServiceTokenSummary> ActiveAsync(ServiceTokenPurpose purpose, Guid tokenId)
    {
        var listed = await AdministeringAsync(store => store.ListActiveAsync(purpose, Cancellation));

        return Assert.Single(listed, row => row.Id == tokenId);
    }

    /// <summary>
    /// A bare container scope, because the repository opens its own RLS scope and a second transaction
    /// on one context is refused.
    /// </summary>
    private async Task<T> ResolvingAsync<TStore, T>(Func<TStore, Task<T>> work)
        where TStore : notnull
    {
        await using var services = database.Scope();

        return await work(services.ServiceProvider.GetRequiredService<TStore>());
    }

    /// <inheritdoc cref="ResolvingAsync{TStore, T}"/>
    private Task<T> VerifyingAsync<T>(Func<IServiceTokenVerificationStore, Task<T>> work) =>
        ResolvingAsync(work);

    /// <inheritdoc cref="ResolvingAsync{TStore, T}"/>
    private Task<T> AdministeringAsync<T>(Func<IServiceTokenAdministrationStore, Task<T>> work) =>
        ResolvingAsync(work);
}

using Microsoft.EntityFrameworkCore;
using Xunit;

using StoredFlow = FinoboPlatform.Infrastructure.Persistence.Entities.AuthFlow;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Writes and probes <c>platform.auth_flow</c> rows past the stores.</summary>
internal static class ExpiredAuthFlows
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>A row a day past its expiry; the credential pair has to satisfy the kind's check constraint.</summary>
    /// <returns>Its id.</returns>
    internal static Task<Guid> ExpiredAuthFlowAsync(
        this PlatformDatabaseFixture database,
        Guid personId,
        string kind,
        string? secretHash,
        string? continuationToken) =>
        database.QueryAsServiceRole(async services =>
        {
            var context = services.Context();
            var row = new StoredFlow
            {
                Id = Guid.NewGuid(),
                Kind = kind,
                PersonId = personId,
                Subject = "udloebet@finobo.dk",
                SecretHash = secretHash,
                ContinuationToken = continuationToken,
                ExpiresAt = DateTime.UtcNow.AddDays(-1),
            };
            context.AuthFlows.Add(row);
            await context.SaveChangesAsync(Cancellation);

            return row.Id;
        });

    /// <summary>Whether any row, of any kind, still carries <paramref name="flowId"/>.</summary>
    internal static Task<bool> AuthFlowExistsAsync(this PlatformDatabaseFixture database, Guid flowId) =>
        database.QueryAsServiceRole(services => services.Context().AuthFlows
            .AsNoTracking()
            .AnyAsync(candidate => candidate.Id == flowId, Cancellation));

    /// <summary>The row carrying <paramref name="flowId"/>, of any kind.</summary>
    /// <exception cref="InvalidOperationException">No row carries it.</exception>
    internal static Task<StoredFlow> AuthFlowAsync(this PlatformDatabaseFixture database, Guid flowId) =>
        database.QueryAsServiceRole(services => services.Context().AuthFlows
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == flowId, Cancellation));
}

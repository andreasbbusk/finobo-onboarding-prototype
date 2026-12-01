using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence.Auth;

/// <summary>The <c>platform.auth_flow</c> queries a contact change runs, over the kinds its caller names.</summary>
internal static class ContactChangeFlows
{
    /// <summary>Replaces the person's open changes of <paramref name="changeKinds"/> with <paramref name="pendingChange"/> as a <paramref name="startKind"/> row.</summary>
    /// <returns><see langword="false"/> where the account has no person row.</returns>
    internal static async Task<bool> StartAsync(
        PlatformDbContext database,
        Guid authUserId,
        PendingContactChange pendingChange,
        string startKind,
        IReadOnlyCollection<string> changeKinds,
        CancellationToken cancellationToken)
    {
        if (await PersonIdAsync(database, authUserId, cancellationToken)
            is not { } personId)
        {
            return false;
        }

        await database.DeleteExpiredAsync(cancellationToken);

        // One open change per person across its kinds, so a restart invalidates the code the
        // previous message carried rather than leaving two live.
        await Rows(database, personId, changeKinds)
            .ExecuteDeleteAsync(cancellationToken);

        database.AuthFlows.Add(Row(personId, startKind, pendingChange));
        await database.SaveChangesAsync(cancellationToken);

        return true;
    }

    /// <summary>Charges one attempt to the account's own <paramref name="kind"/> flow and reads it back as charged.</summary>
    /// <returns><see langword="null"/> where none is open, unexpired and under the cap.</returns>
    internal static async Task<PendingContactChange?> ChargeAsync(
        PlatformDbContext database,
        Guid authUserId,
        Guid flowId,
        string kind,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        var chargedRows = await Owned(database, authUserId, flowId, kind)
            .ChargeAsync(now, maxAttempts, cancellationToken);

        return chargedRows == 0 ? null : await ReadAsync(database, authUserId, flowId, kind, cancellationToken);
    }

    /// <summary>Gives back one attempt to the flow while it is still a <paramref name="kind"/> row.</summary>
    internal static Task<int> RefundAsync(
        PlatformDbContext database,
        Guid flowId,
        string kind,
        CancellationToken cancellationToken) =>
        database.AuthFlows
            .Where(flow => flow.Kind == kind)
            .RefundAsync(flowId, cancellationToken);

    /// <summary>Deletes the flow and every other open change of <paramref name="changeKinds"/> its person holds.</summary>
    internal static async Task<int> ConsumeAsync(
        PlatformDbContext database,
        Guid flowId,
        IReadOnlyCollection<string> changeKinds,
        CancellationToken cancellationToken)
    {
        var personId = await database.AuthFlows
            .Where(flow => flow.Id == flowId)
            .Select(flow => (Guid?)flow.PersonId)
            .SingleOrDefaultAsync(cancellationToken);

        // Concurrent starts can leave a second row, which must not stay redeemable once the change lands.
        return personId is { } ownerPersonId
            ? await Rows(database, ownerPersonId, changeKinds).ExecuteDeleteAsync(cancellationToken)
            : 0;
    }

    // Concurrent starts can leave a second row, which must not stay redeemable once the change lands.
    /// <summary>Deletes every open change of <paramref name="changeKinds"/> the account's person holds.</summary>
    internal static Task<int> DeleteOpenAsync(
        PlatformDbContext database,
        Guid authUserId,
        IReadOnlyCollection<string> changeKinds,
        CancellationToken cancellationToken) =>
        database.AuthFlows
            .Where(flow => flow.Person.AuthUserId == authUserId && changeKinds.Contains(flow.Kind))
            .ExecuteDeleteAsync(cancellationToken);

    // The person predicate is what stops one account redeeming another's flow.
    /// <summary>The account's own <paramref name="kind"/> flow with <paramref name="flowId"/>.</summary>
    internal static IQueryable<AuthFlow> Owned(PlatformDbContext database, Guid authUserId, Guid flowId, string kind) =>
        database.AuthFlows
            .Where(flow => flow.Id == flowId && flow.Kind == kind)
            .Where(flow => flow.Person.AuthUserId == authUserId);

    private static async Task<PendingContactChange?> ReadAsync(
        PlatformDbContext database,
        Guid authUserId,
        Guid flowId,
        string kind,
        CancellationToken cancellationToken)
    {
        var row = await Owned(database, authUserId, flowId, kind)
            .AsNoTracking()
            .Select(flow => new
            {
                flow.Id,
                flow.Subject,
                flow.SecretHash,
                flow.Attempts,
                flow.ExpiresAt,
            })
            .SingleOrDefaultAsync(cancellationToken);

        // Nullable only for the token-carrying kinds; the check constraint requires it for a contact change.
        return row is { SecretHash: { Length: > 0 } digest }
            ? new PendingContactChange(row.Id, row.Subject, digest, row.Attempts, Utc(row.ExpiresAt))
            : null;
    }

    private static IQueryable<AuthFlow> Rows(PlatformDbContext database, Guid personId, IReadOnlyCollection<string> changeKinds) =>
        database.AuthFlows.Where(flow => flow.PersonId == personId && changeKinds.Contains(flow.Kind));

    private static Task<Guid?> PersonIdAsync(
        PlatformDbContext database,
        Guid authUserId,
        CancellationToken cancellationToken) =>
        database.People
            .Where(person => person.AuthUserId == authUserId)
            .Select(person => (Guid?)person.Id)
            .SingleOrDefaultAsync(cancellationToken);

    // The row keeps the domain's id because that id salts the digest.
    private static AuthFlow Row(Guid personId, string kind, PendingContactChange pendingChange) =>
        new()
        {
            Id = pendingChange.Id,
            Kind = kind,
            PersonId = personId,
            Subject = pendingChange.NewValue,
            SecretHash = pendingChange.SecretHash,
            Attempts = pendingChange.Attempts,
            ExpiresAt = pendingChange.ExpiresAt.UtcDateTime,
        };

    private static DateTimeOffset Utc(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}

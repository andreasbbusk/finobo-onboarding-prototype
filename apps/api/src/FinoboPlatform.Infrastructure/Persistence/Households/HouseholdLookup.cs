using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>The caller's household: its members, each adult's current income, and its live invite.</summary>
internal sealed class HouseholdLookup(
    PlatformScopeFactory scopes,
    IPersonDirectory people,
    ILogger logger,
    TimeProvider clock)
{
    /// <summary>The caller's household, read as the caller under RLS.</summary>
    /// <exception cref="NotFoundException">They have no person row, or a person row with no household.</exception>
    /// <exception cref="InternalErrorException">The read failed in the database.</exception>
    internal async Task<Household> FindHouseholdAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        var household = await scopes.RunAsUserAsync(
            authUserId,
            database => ReadAsync(database, authUserId, cancellationToken),
            logger.LogReadFailed,
            HouseholdMessages.ReadFailed,
            cancellationToken);

        // After the caller's transaction: the shared connection cannot hold two.
        return household with { Invite = await LiveInviteOfAsync(household.Id, cancellationToken) };
    }

    /// <summary>The caller's person id, or null when they have no person row.</summary>
    /// <exception cref="InternalErrorException">The lookup failed in the database.</exception>
    internal Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken) =>
        scopes.RunAsUserAsync(
            authUserId,
            _ => people.FindPersonIdAsync(authUserId, cancellationToken),
            logger.LogReadFailed,
            HouseholdMessages.ReadFailed,
            cancellationToken);

    /// <summary>The caller's household, or not found.</summary>
    private async Task<Household> ReadAsync(
        PlatformDbContext database,
        Guid authUserId,
        CancellationToken cancellationToken)
    {
        var personId = await people.FindPersonIdAsync(authUserId, cancellationToken);

        if (personId is null)
        {
            throw new NotFoundException(AuthMessages.PersonNotFound);
        }

        return await ForPersonAsync(database, personId.Value, cancellationToken)
            ?? throw new NotFoundException(AuthMessages.PersonNotFound);
    }

    /// <summary>
    /// The household's live invite, if any, read as <c>service_role</c> in its own scope.
    /// </summary>
    private Task<HouseholdInviteSnapshot?> LiveInviteOfAsync(Guid householdId, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => ReadLiveInviteAsync(
                database,
                householdId,
                clock.GetUtcNow().UtcDateTime,
                cancellationToken),
            logger.LogReadFailed,
            HouseholdMessages.ReadFailed,
            cancellationToken);

    /// <summary>The household's live invite, if it still has an email.</summary>
    private static async Task<HouseholdInviteSnapshot?> ReadLiveInviteAsync(
        PlatformDbContext database,
        Guid householdId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var invite = await database.HouseholdInvites
            .AsNoTracking()
            .Where(row => row.HouseholdId == householdId)
            .Where(HouseholdLiveInvite.IsLive(now))
            .Select(row => new { row.ExpiresAt, row.CreatedAt, Email = row.InvitedPerson.Email })
            .SingleOrDefaultAsync(cancellationToken);

        if (invite is not { Email: { } email })
        {
            return null;
        }

        return new HouseholdInviteSnapshot(email, Utc(invite.ExpiresAt), Utc(invite.CreatedAt));
    }

    /// <summary>The stored instant as UTC.</summary>
    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <summary>Null where the person has no household — signup provisions one for every account.</summary>
    private static async Task<Household?> ForPersonAsync(
        PlatformDbContext database,
        Guid personId,
        CancellationToken cancellationToken)
    {
        var householdId = await database.People
            .AsNoTracking()
            .Where(person => person.Id == personId)
            .Select(person => person.HouseholdId)
            .FirstOrDefaultAsync(cancellationToken);

        if (householdId is not { } id)
        {
            return null;
        }

        return new Household(id, await MembersOfAsync(database, id, personId, cancellationToken));
    }

    /// <summary>
    /// Every person linked to <paramref name="householdId"/>, adults first, then oldest
    /// <c>created_at</c> / <c>id</c> within each group. The snapshot keeps that order when it
    /// splits. Each adult brings only the latest income pair; history is a separate read.
    /// </summary>
    private static async Task<List<HouseholdMemberRow>> MembersOfAsync(
        PlatformDbContext database,
        Guid householdId,
        Guid callerPersonId,
        CancellationToken cancellationToken)
    {
        var rows = await database.People
            .AsNoTracking()
            .Where(member => member.HouseholdId == householdId)
            .OrderBy(member => member.IsChild)
            .ThenBy(member => member.CreatedAt)
            .Select(member => new
            {
                member.Id,
                member.FirstName,
                member.LastName,
                member.DateOfBirth,
                member.JobTitle,
                member.HiredOn,
                member.Email,
                member.Phone,
                HasLogin = member.AuthUserId != null,
                IsSelf = member.Id == callerPersonId,
                member.IsChild,
                member.IsPartTime,
                Latest = member.Economies
                    .OrderByDescending(economy => economy.CreatedAt)
                    .ThenByDescending(economy => economy.Id)
                    .Select(economy => new { economy.GrossIncomeMonthly, economy.NetIncomeMonthly })
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return rows.ConvertAll(row => new HouseholdMemberRow(
            row.Id,
            row.FirstName,
            row.LastName,
            row.DateOfBirth,
            row.JobTitle,
            row.HiredOn,
            row.Email,
            row.Phone,
            row.HasLogin,
            row.IsSelf,
            row.IsChild,
            row.IsPartTime,
            row.IsChild || row.Latest is null
                ? null
                : new CurrentIncome(row.Latest.GrossIncomeMonthly, row.Latest.NetIncomeMonthly)));
    }
}

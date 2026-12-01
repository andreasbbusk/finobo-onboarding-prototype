using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using HouseholdInviteEntity = FinoboPlatform.Infrastructure.Persistence.Entities.HouseholdInvite;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>Accepting an invite: the invitee moves into the inviter's household, and an abandoned one goes.</summary>
internal sealed class HouseholdInviteAcceptance(PlatformScopeFactory scopes, ILogger logger, TimeProvider clock)
{
    /// <summary>Moves the invited person into the inviter's household.</summary>
    internal async Task AcceptInviteAsync(Guid authUserId, string rawToken, CancellationToken cancellationToken)
    {
        HouseholdInviteToken.RejectBlank(rawToken);

        try
        {
            await scopes.RunAsBackendAsync(
                database => AcceptInviteCoreAsync(database, authUserId, rawToken, cancellationToken),
                cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw DbFailure.Failed(
                failure,
                (sqlState, message, hint) => logger.LogAcceptInviteFailed(authUserId, sqlState, message, hint),
                HouseholdMessages.AcceptInviteFailed);
        }
    }

    /// <summary>Moves the invited person and drops an abandoned household.</summary>
    private async Task AcceptInviteCoreAsync(
        PlatformDbContext database,
        Guid authUserId,
        string rawToken,
        CancellationToken cancellationToken)
    {
        var tokenHash = ServiceTokenSecret.Hash(rawToken);
        var now = clock.GetUtcNow().UtcDateTime;

        var invite = await LockInviteForAcceptAsync(database, tokenHash, now, cancellationToken);
        var invitedPerson = await HouseholdLocks.LockAndReadPersonAsync(database, invite.InvitedPersonId, cancellationToken);

        if (invitedPerson.AuthUserId != authUserId)
        {
            throw new BadRequestException(HouseholdMessages.InviteCallerMismatch);
        }

        var inviterHouseholdId = invite.HouseholdId;
        var oldHouseholdId = invitedPerson.HouseholdId;

        if (oldHouseholdId != inviterHouseholdId)
        {
            await HouseholdMemberRules.GuardCapAsync(database, inviterHouseholdId, isChild: false, cancellationToken);
        }

        invite.AcceptedAt = now;
        invitedPerson.HouseholdId = inviterHouseholdId;
        HouseholdMemberRules.MarkFullTimeAdult(invitedPerson);

        if (HasSeparateHousehold(oldHouseholdId, inviterHouseholdId))
        {
            await DeleteHouseholdIfAbandonedAsync(database, oldHouseholdId!.Value, invitedPerson.Id, cancellationToken);
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The invite for the token, locked. Missing, unmailed, revoked, accepted and expired throw.</summary>
    private static async Task<HouseholdInviteEntity> LockInviteForAcceptAsync(
        PlatformDbContext database,
        string tokenHash,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var inviteBeforeLock = await database.HouseholdInvites
            .AsNoTracking()
            .Where(row => row.TokenHash == tokenHash)
            .Select(row => new { row.Id, row.HouseholdId, row.InvitedPersonId })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new BadRequestException(HouseholdMessages.InviteTokenInvalid);

        var inviteeHouseholdIdBeforeLock = await database.People
            .AsNoTracking()
            .Where(person => person.Id == inviteBeforeLock.InvitedPersonId)
            .Select(person => person.HouseholdId)
            .SingleOrDefaultAsync(cancellationToken);

        foreach (var householdId in OrderedHouseholdIds(inviteBeforeLock.HouseholdId, inviteeHouseholdIdBeforeLock))
        {
            await HouseholdLocks.LockHouseholdAsync(database, householdId, cancellationToken);
        }

        await HouseholdLocks.LockInviteAsync(database, inviteBeforeLock.Id, cancellationToken);

        var invite = await database.HouseholdInvites.SingleAsync(row => row.Id == inviteBeforeLock.Id, cancellationToken);
        GuardLiveInvite(invite, now);

        return invite;
    }

    /// <summary>Refuses an unmailed, revoked, accepted or expired invite.</summary>
    private static void GuardLiveInvite(HouseholdInviteEntity invite, DateTime now)
    {
        if (invite.MailedAt is null)
        {
            throw new BadRequestException(HouseholdMessages.InviteTokenInvalid);
        }

        if (HouseholdLiveInvite.IsLive(invite, now))
        {
            return;
        }

        if (invite.RevokedAt is not null)
        {
            throw new BadRequestException(HouseholdMessages.InviteRevoked);
        }

        if (invite.AcceptedAt is not null)
        {
            throw new BadRequestException(HouseholdMessages.InviteAlreadyAccepted);
        }

        throw new BadRequestException(HouseholdMessages.InviteExpired);
    }

    /// <summary>The household ids to lock, lower id first when there are two.</summary>
    private static IEnumerable<Guid> OrderedHouseholdIds(Guid inviterHouseholdId, Guid? inviteeHouseholdId)
    {
        if (!HasSeparateHousehold(inviteeHouseholdId, inviterHouseholdId))
        {
            yield return inviterHouseholdId;
            yield break;
        }

        var oldHouseholdId = inviteeHouseholdId!.Value;

        if (LocksBefore(oldHouseholdId, inviterHouseholdId))
        {
            yield return oldHouseholdId;
            yield return inviterHouseholdId;
        }
        else
        {
            yield return inviterHouseholdId;
            yield return oldHouseholdId;
        }
    }

    /// <summary>Whether the invitee has a household of their own to lock.</summary>
    private static bool HasSeparateHousehold(Guid? inviteeHouseholdId, Guid inviterHouseholdId) =>
        inviteeHouseholdId is { } oldHouseholdId && oldHouseholdId != inviterHouseholdId;

    /// <summary>Lower id first, so two accepts cannot deadlock on the pair of household locks.</summary>
    private static bool LocksBefore(Guid left, Guid right) => left.CompareTo(right) < 0;

    /// <summary>Removes the old household when nobody with a login remains.</summary>
    private static async Task DeleteHouseholdIfAbandonedAsync(
        PlatformDbContext database,
        Guid oldHouseholdId,
        Guid movingPersonId,
        CancellationToken cancellationToken)
    {
        var remaining = await database.People
            .Where(person => person.HouseholdId == oldHouseholdId && person.Id != movingPersonId)
            .ToListAsync(cancellationToken);

        if (remaining.Exists(person => person.AuthUserId is not null))
        {
            return;
        }

        // Placeholder partner and children go with the household
        database.People.RemoveRange(remaining);

        var oldHousehold = await database.Households.SingleAsync(row => row.Id == oldHouseholdId, cancellationToken);
        database.Households.Remove(oldHousehold);
    }
}

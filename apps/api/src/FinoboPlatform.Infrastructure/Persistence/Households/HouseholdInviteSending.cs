using System.Diagnostics.CodeAnalysis;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using HouseholdInviteEntity = FinoboPlatform.Infrastructure.Persistence.Entities.HouseholdInvite;
using Person = FinoboPlatform.Infrastructure.Persistence.Entities.Person;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>
/// Sending an invite, as two short transactions around the mail: save it unmailed, then make
/// it live once the mail is delivered, or delete it when the mail is not.
/// </summary>
internal sealed class HouseholdInviteSending(
    PlatformScopeFactory scopes,
    ILogger logger,
    TimeProvider clock,
    TimeSpan inviteLifetime)
{
    /// <summary>Saves an invite for the caller's household that is not live until it is mailed.</summary>
    /// <returns>The new invite's id, the raw token to mail and the caller's first name.</returns>
    internal Task<HouseholdInviteIssued> SaveUnmailedInviteAsync(
        Guid authUserId,
        HouseholdInvite invite,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invite);

        return RunSendStepAsync(
            authUserId,
            database => SaveUnmailedInviteCoreAsync(database, authUserId, invite, cancellationToken),
            cancellationToken);
    }

    /// <summary>Revokes the caller's live invite and makes the mailed one live in its place.</summary>
    internal Task ReplaceLiveInviteAsync(
        Guid authUserId,
        HouseholdInvite invite,
        HouseholdInviteIssued mailed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invite);
        ArgumentNullException.ThrowIfNull(mailed);

        return RunSendStepAsync(
            authUserId,
            async database =>
            {
                await ReplaceLiveInviteCoreAsync(database, authUserId, invite, mailed, cancellationToken);
                return true;
            },
            cancellationToken);
    }

    /// <summary>Deletes an invite whose mail was not delivered, and the placeholder saving it added.</summary>
    internal Task DeleteUnmailedInviteAsync(
        Guid authUserId,
        HouseholdInviteIssued unmailed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unmailed);

        return RunSendStepAsync(
            authUserId,
            async database =>
            {
                await DeleteUnmailedInviteCoreAsync(database, unmailed, cancellationToken);
                return true;
            },
            cancellationToken);
    }

    /// <summary>One send step as the backend, with the send's failure mapping.</summary>
    private async Task<T> RunSendStepAsync<T>(
        Guid authUserId,
        Func<PlatformDbContext, Task<T>> work,
        CancellationToken cancellationToken)
    {
        try
        {
            return await scopes.RunAsBackendAsync(
                database =>
                {
                    // The context outlives the previous step's transaction, so what it tracks may be stale.
                    database.ChangeTracker.Clear();
                    return work(database);
                },
                cancellationToken);
        }
        catch (Exception failure) when (HouseholdMemberRules.IsUniqueViolation(failure))
        {
            throw new BadRequestException(HouseholdMessages.EmailAlreadyInUse);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw DbFailure.Failed(
                failure,
                (sqlState, message, hint) => logger.LogSendInviteFailed(authUserId, sqlState, message, hint),
                HouseholdMessages.SendInviteFailed);
        }
    }

    /// <summary>Writes the invite without mailed_at and returns the raw token once.</summary>
    private async Task<HouseholdInviteIssued> SaveUnmailedInviteCoreAsync(
        PlatformDbContext database,
        Guid authUserId,
        HouseholdInvite invite,
        CancellationToken cancellationToken)
    {
        var inviting = await LockInvitingHouseholdAsync(database, authUserId, invite.Email, cancellationToken);

        var (invitedPersonId, addedPlaceholder) = await HouseholdInvitedPerson.FindOrAddPlaceholderAsync(
            database,
            inviting.HouseholdId,
            inviting.Partner,
            invite,
            cancellationToken);

        // Only the hash is stored. The raw token goes back once, so the caller can mail it.
        var rawToken = ServiceTokenSecret.Generate();
        var now = clock.GetUtcNow().UtcDateTime;

        var storedInvite = new HouseholdInviteEntity
        {
            Id = Guid.NewGuid(),
            HouseholdId = inviting.HouseholdId,
            InvitedByPersonId = inviting.Caller.Id,
            InvitedPersonId = invitedPersonId,
            TokenHash = ServiceTokenSecret.Hash(rawToken),
            ExpiresAt = now.Add(inviteLifetime),
            CreatedAt = now,
        };

        database.HouseholdInvites.Add(storedInvite);
        await database.SaveChangesAsync(cancellationToken);

        return new HouseholdInviteIssued(storedInvite.Id, rawToken, inviting.Caller.FirstName!, addedPlaceholder);
    }

    /// <summary>Revokes the live invite, settles the invited person and stamps mailed_at.</summary>
    private async Task ReplaceLiveInviteCoreAsync(
        PlatformDbContext database,
        Guid authUserId,
        HouseholdInvite invite,
        HouseholdInviteIssued mailed,
        CancellationToken cancellationToken)
    {
        var inviting = await LockInvitingHouseholdAsync(database, authUserId, invite.Email, cancellationToken);

        var mailedInvite = await database.HouseholdInvites.SingleOrDefaultAsync(
            row => row.Id == mailed.InviteId
                && row.HouseholdId == inviting.HouseholdId
                && row.MailedAt == null
                && row.AcceptedAt == null
                && row.RevokedAt == null,
            cancellationToken)
            ?? throw new InternalErrorException(HouseholdMessages.SendInviteFailed);

        var now = clock.GetUtcNow().UtcDateTime;
        await HouseholdInviteRevocation.RevokeLiveInviteAsync(database, inviting.HouseholdId, now, cancellationToken);

        var invitedPersonId = await HouseholdInvitedPerson.ResolveAsync(
            database,
            inviting.HouseholdId,
            inviting.Partner,
            invite,
            cancellationToken);

        if (invitedPersonId != mailedInvite.InvitedPersonId)
        {
            throw new InternalErrorException(HouseholdMessages.SendInviteFailed);
        }

        mailedInvite.MailedAt = now;
        await database.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Deletes the unmailed row, then the placeholder it added when nothing else names it.</summary>
    private static async Task DeleteUnmailedInviteCoreAsync(
        PlatformDbContext database,
        HouseholdInviteIssued unmailed,
        CancellationToken cancellationToken)
    {
        var stored = await database.HouseholdInvites
            .AsNoTracking()
            .Where(row => row.Id == unmailed.InviteId && row.MailedAt == null)
            .Select(row => new { row.HouseholdId, row.InvitedPersonId })
            .SingleOrDefaultAsync(cancellationToken);

        if (stored is null)
        {
            return;
        }

        await HouseholdLocks.LockHouseholdAsync(database, stored.HouseholdId, cancellationToken);

        await database.HouseholdInvites
            .Where(row => row.Id == unmailed.InviteId && row.MailedAt == null)
            .ExecuteDeleteAsync(cancellationToken);

        if (!unmailed.AddedPlaceholder)
        {
            return;
        }

        await database.People
            .Where(person =>
                person.Id == stored.InvitedPersonId
                && person.AuthUserId == null
                && !database.HouseholdInvites.Any(row => row.InvitedPersonId == person.Id))
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>Locks the caller's household and refuses an invite it may not send.</summary>
    private static async Task<InvitingHousehold> LockInvitingHouseholdAsync(
        PlatformDbContext database,
        Guid authUserId,
        string invitedEmail,
        CancellationToken cancellationToken)
    {
        var caller = await database.People.SingleOrDefaultAsync(person => person.AuthUserId == authUserId, cancellationToken);

        if (caller?.HouseholdId is not { } householdId)
        {
            throw new NotFoundException(AuthMessages.PersonNotFound);
        }

        await HouseholdLocks.LockHouseholdAsync(database, householdId, cancellationToken);

        var adults = await database.People
            .Where(person => person.HouseholdId == householdId && !person.IsChild)
            .ToListAsync(cancellationToken);

        var partner = adults.FirstOrDefault(person => person.Id != caller.Id);

        GuardInvite(caller, partner, invitedEmail);

        return new InvitingHousehold(caller, householdId, partner);
    }

    /// <summary>Refuses the caller's own address, a logged-in partner's address, or a full household.</summary>
    private static void GuardInvite(Person caller, Person? partner, string invitedEmail)
    {
        if (string.Equals(caller.Email, invitedEmail, StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException(HouseholdMessages.InviteOwnEmailNotAllowed);
        }

        if (HasNoLogin(partner))
        {
            return;
        }

        var isPartnersEmail = string.Equals(partner.Email, invitedEmail, StringComparison.OrdinalIgnoreCase);

        if (isPartnersEmail)
        {
            throw new BadRequestException(HouseholdMessages.InvitePartnersEmailNotAllowed);
        }

        throw new BadRequestException(HouseholdMessages.HouseholdAlreadyHasTwoLoggedInAdults);
    }

    /// <summary>Whether the partner row has no auth user.</summary>
    private static bool HasNoLogin([NotNullWhen(false)] Person? partner) =>
        partner is not { AuthUserId: not null };

    /// <summary>The locked household an invite is sent from, with the other adult if there is one.</summary>
    private sealed record InvitingHousehold(Person Caller, Guid HouseholdId, Person? Partner);
}

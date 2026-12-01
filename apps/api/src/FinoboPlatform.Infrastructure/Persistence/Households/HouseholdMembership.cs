using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Economy = FinoboPlatform.Infrastructure.Persistence.Entities.Economy;
using Person = FinoboPlatform.Infrastructure.Persistence.Entities.Person;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>Adding a member to the caller's household, and removing one who has no login.</summary>
internal sealed class HouseholdMembership(PlatformScopeFactory scopes, ILogger logger)
{
    /// <summary>Adds a member to the caller's household.</summary>
    /// <returns>The new person's id.</returns>
    internal async Task<Guid> LinkAsync(Guid authUserId, HouseholdMember member, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(member);

        try
        {
            return await scopes.RunAsBackendAsync(
                database => LinkPersonAsync(database, authUserId, member, cancellationToken),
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
                (sqlState, message, hint) => logger.LogLinkFailed(authUserId, sqlState, message, hint),
                HouseholdMessages.LinkFailed);
        }
    }

    /// <summary>Removes a household member who has no login of their own.</summary>
    /// <returns>The person's id.</returns>
    internal Task<Guid> UnlinkAsync(Guid authUserId, Guid personId, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => UnlinkPersonAsync(database, authUserId, personId, cancellationToken),
            (errorCode, dbMessage, hint) => logger.LogUnlinkFailed(personId, errorCode, dbMessage, hint),
            HouseholdMessages.UnlinkFailed,
            cancellationToken);

    /// <summary>
    /// Locks the household row first so two concurrent links cannot both land past the cap;
    /// the cap trigger takes the same lock as a backstop. Income figures in the body,
    /// including 0, are one append-only row in the same <c>SaveChanges</c>.
    /// </summary>
    private static async Task<Guid> LinkPersonAsync(
        PlatformDbContext database,
        Guid authUserId,
        HouseholdMember member,
        CancellationToken cancellationToken)
    {
        if (await HouseholdMemberRules.HouseholdIdOfAsync(database, authUserId, cancellationToken) is not { } householdId)
        {
            throw new NotFoundException(AuthMessages.PersonNotFound);
        }

        await HouseholdLocks.LockHouseholdAsync(database, householdId, cancellationToken);

        await HouseholdMemberRules.GuardCapAsync(database, householdId, member.IsChild, cancellationToken);

        var person = NewMember(householdId, member);
        database.People.Add(person);

        if (!member.IsChild && (member.GrossIncomeMonthly is not null || member.NetIncomeMonthly is not null))
        {
            database.Economies.Add(new Economy
            {
                PersonId = person.Id,
                GrossIncomeMonthly = member.GrossIncomeMonthly ?? 0,
                NetIncomeMonthly = member.NetIncomeMonthly ?? 0,
            });
        }

        await database.SaveChangesAsync(cancellationToken);

        return person.Id;
    }

    /// <summary>A person row for the household. A child's job fields stay empty.</summary>
    private static Person NewMember(Guid householdId, HouseholdMember member) =>
        new()
        {
            Id = Guid.NewGuid(),
            HouseholdId = householdId,
            IsChild = member.IsChild,
            IsPartTime = member.IsPartTime,
            FirstName = member.FirstName,
            LastName = member.LastName,
            DateOfBirth = member.DateOfBirth,
            JobTitle = member.IsChild ? null : member.JobTitle,
            HiredOn = member.IsChild ? null : member.HiredOn,
            Email = member.Email,
            Phone = member.Phone,
        };

    /// <summary>
    /// Locks the household row first, same as link. A member with their own login is refused
    /// before the delete runs; the database cascades that person's economy rows.
    /// </summary>
    private static async Task<Guid> UnlinkPersonAsync(
        PlatformDbContext database,
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken)
    {
        if (await HouseholdMemberRules.HouseholdIdOfAsync(database, authUserId, cancellationToken) is not { } householdId)
        {
            throw new NotFoundException(HouseholdMessages.MemberNotFound);
        }

        await HouseholdLocks.LockHouseholdAsync(database, householdId, cancellationToken);

        var member = await database.People.SingleOrDefaultAsync(
            person => person.Id == personId && person.HouseholdId == householdId,
            cancellationToken);

        if (member is null)
        {
            throw new NotFoundException(HouseholdMessages.MemberNotFound);
        }

        if (member.AuthUserId is not null)
        {
            throw new BadRequestException(HouseholdMessages.AdultWithLoginCannotBeUnlinked);
        }

        database.People.Remove(member);
        await database.SaveChangesAsync(cancellationToken);

        return member.Id;
    }
}

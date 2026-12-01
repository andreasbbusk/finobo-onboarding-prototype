using System.Diagnostics.CodeAnalysis;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Infrastructure.Persistence.People;
using Microsoft.EntityFrameworkCore;
using Person = FinoboPlatform.Infrastructure.Persistence.Entities.Person;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>The person row an invite points at, before and after its mail is delivered.</summary>
internal static class HouseholdInvitedPerson
{
    /// <summary>
    /// The person an unmailed invite points at. Only a household with no other adult gets a
    /// new placeholder, so the person rows the live invite depends on stay as they are.
    /// </summary>
    internal static async Task<(Guid PersonId, bool AddedPlaceholder)> FindOrAddPlaceholderAsync(
        PlatformDbContext database,
        Guid householdId,
        Person? partner,
        HouseholdInvite invite,
        CancellationToken cancellationToken)
    {
        var personWithEmail = await FindPersonByEmailAsync(database, invite.Email, cancellationToken);

        if (personWithEmail is not null)
        {
            return (personWithEmail.Id, false);
        }

        if (partner is not null)
        {
            return (partner.Id, false);
        }

        return (AddPlaceholder(database, householdId, invite), true);
    }

    /// <summary>The person row a mailed invite points at, existing or the filled partner placeholder.</summary>
    internal static async Task<Guid> ResolveAsync(
        PlatformDbContext database,
        Guid householdId,
        Person? partner,
        HouseholdInvite invite,
        CancellationToken cancellationToken)
    {
        var personWithEmail = await FindPersonByEmailAsync(database, invite.Email, cancellationToken);

        if (personWithEmail is not null)
        {
            ReleaseUnclaimedPlaceholder(database, partner, personWithEmail.Id);
            return personWithEmail.Id;
        }

        if (partner is null)
        {
            return AddPlaceholder(database, householdId, invite);
        }

        partner.Email = invite.Email;
        partner.FirstName = invite.FirstName;

        return partner.Id;
    }

    /// <summary>The person already stored under that email, if any.</summary>
    private static Task<Person?> FindPersonByEmailAsync(
        PlatformDbContext database,
        string email,
        CancellationToken cancellationToken) =>
        database.People
            .Where(PersonEmailMatch.SameAs(email))
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Drops a no-login adult placeholder when the invited person is someone else, so accept is not at the cap.</summary>
    private static void ReleaseUnclaimedPlaceholder(PlatformDbContext database, Person? partner, Guid invitedPersonId)
    {
        if (IsUnclaimedPlaceholderForSomeoneElse(partner, invitedPersonId))
        {
            database.People.Remove(partner);
        }
    }

    /// <summary>Inserts a no-login adult placeholder for the invitee.</summary>
    private static Guid AddPlaceholder(PlatformDbContext database, Guid householdId, HouseholdInvite invite)
    {
        var placeholder = new Person
        {
            Id = Guid.NewGuid(),
            HouseholdId = householdId,
            Email = invite.Email,
            FirstName = invite.FirstName,
        };
        HouseholdMemberRules.MarkFullTimeAdult(placeholder);

        database.People.Add(placeholder);

        return placeholder.Id;
    }

    /// <summary>Whether the no-login partner is a different person than the one invited.</summary>
    private static bool IsUnclaimedPlaceholderForSomeoneElse(
        [NotNullWhen(true)] Person? partner,
        Guid invitedPersonId) =>
        partner is { AuthUserId: null } && partner.Id != invitedPersonId;
}

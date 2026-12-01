using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>A live invite written through the household port, without a mailer.</summary>
internal static class MailedInvites
{
    /// <summary>Saves the invite and makes it live, as a send whose mail was delivered does.</summary>
    internal static async Task<HouseholdInviteIssued> SendMailedInviteAsync(
        this IHouseholdRepository repository,
        Guid authUserId,
        HouseholdInvite invite,
        CancellationToken cancellationToken)
    {
        var issued = await repository.SaveUnmailedInviteAsync(authUserId, invite, cancellationToken);
        await repository.ReplaceLiveInviteAsync(authUserId, invite, issued, cancellationToken);

        return issued;
    }
}

using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>The check a raw invite token gets before any database work.</summary>
internal static class HouseholdInviteToken
{
    /// <exception cref="BadRequestException">The token is empty or whitespace.</exception>
    internal static void RejectBlank(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            throw new BadRequestException(HouseholdMessages.InviteTokenInvalid);
        }
    }
}

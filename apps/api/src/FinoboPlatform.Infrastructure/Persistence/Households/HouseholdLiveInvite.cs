using System.Linq.Expressions;
using HouseholdInvite = FinoboPlatform.Infrastructure.Persistence.Entities.HouseholdInvite;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>A live invite has been mailed, and is not accepted, revoked or expired.</summary>
internal static class HouseholdLiveInvite
{
    /// <summary>EF Core translates this in a <c>Where</c>.</summary>
    internal static Expression<Func<HouseholdInvite, bool>> IsLive(DateTime now) =>
        invite => invite.MailedAt != null
            && invite.AcceptedAt == null
            && invite.RevokedAt == null
            && invite.ExpiresAt > now;

    /// <summary>The same rule on one row, so the caller can name which part failed.</summary>
    internal static bool IsLive(HouseholdInvite invite, DateTime now) => IsLive(now).Compile()(invite);
}

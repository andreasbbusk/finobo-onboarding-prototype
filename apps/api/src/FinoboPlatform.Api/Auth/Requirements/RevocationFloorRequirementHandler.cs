using System.Globalization;
using System.Security.Claims;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Identity.Web;

namespace FinoboPlatform.Api.Auth.Requirements;

/// <summary>Refuses an access token issued before the account's revocation floor.</summary>
internal sealed class RevocationFloorRequirementHandler : AuthorizationHandler<RevocationFloorRequirement>
{
    /// <inheritdoc/>
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        RevocationFloorRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Unauthenticated callers are left unsatisfied, not failed, so they get 401 rather than 403.
        if (context.Resource is not HttpContext http
            || context.User.GetObjectId() is not { } objectId
            || !Guid.TryParse(objectId, out var accountId))
        {
            return;
        }

        var floors = http.RequestServices.GetRequiredService<IRevocationFloorReader>();
        var floor = await floors.FindFloorAsync(accountId, http.RequestAborted);

        if (!RevocationFloor.Refuses(floor, IssuedAt(context.User)))
        {
            context.Succeed(requirement);
        }
    }

    /// <returns><see cref="DateTimeOffset.MinValue"/> when unreadable, so any floor refuses an undated token.</returns>
    private static DateTimeOffset IssuedAt(ClaimsPrincipal user) =>
        long.TryParse(
            user.FindFirst("iat")?.Value,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : DateTimeOffset.MinValue;
}

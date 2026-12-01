using FinoboPlatform.Api.Auth.Requirements;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Authorization.Policy;

namespace FinoboPlatform.Api.Auth;

/// <summary>Throws a refused policy as an exception, so it reaches the error envelope.</summary>
internal sealed class PlatformAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    /// <summary>Serves the request, or throws the refusal it earned.</summary>
    /// <exception cref="UnauthorizedException">No usable session was presented.</exception>
    /// <exception cref="ForbiddenException">A requirement other than the session was refused.</exception>
    public Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(authorizeResult);

        return authorizeResult.Succeeded ? next(context) : throw Refusal(policy, authorizeResult);
    }

    // A challenge carries no AuthorizationFailure; only a policy requiring a user answers 401,
    // so a missing proof cookie stays a 403.
    private static AppException Refusal(AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        var refused = result.AuthorizationFailure?.FailedRequirements ?? [];

        // A revoked token is a 401 like an absent one, checked before any other refusal
        // because a dead session is the failure the caller can act on (D153).
        return (result.Challenged && policy.Requirements.OfType<DenyAnonymousAuthorizationRequirement>().Any())
            || refused.OfType<RevocationFloorRequirement>().Any()
                ? new UnauthorizedException()
                : Forbidden(result, refused);
    }

    private static ForbiddenException Forbidden(
        PolicyAuthorizationResult result,
        IEnumerable<IAuthorizationRequirement> refused) =>
        refused.OfType<PhoneVerifiedProofRequirement>().Any() || result.Challenged
            ? new ForbiddenException(AuthMessages.PhoneVerificationRequired)
            : new ForbiddenException();
}

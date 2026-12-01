using FinoboPlatform.Api.Auth.Requirements;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace FinoboPlatform.Api.Auth;

/// <summary>Throws a refused policy as an exception, so it reaches the error envelope.</summary>
internal sealed class PlatformAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    /// <summary>Serves the request, or throws the refusal it earned.</summary>
    /// <exception cref="ForbiddenException">The phone-verified proof was missing or refused.</exception>
    public Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(authorizeResult);

        return authorizeResult.Succeeded ? next(context) : throw Refusal(authorizeResult);
    }

    // The phone-verified proof is the only policy, so every refusal is a 403; a missing cookie challenges.
    private static ForbiddenException Refusal(PolicyAuthorizationResult result) =>
        Forbidden(result, result.AuthorizationFailure?.FailedRequirements ?? []);

    private static ForbiddenException Forbidden(
        PolicyAuthorizationResult result,
        IEnumerable<IAuthorizationRequirement> refused) =>
        refused.OfType<PhoneVerifiedProofRequirement>().Any() || result.Challenged
            ? new ForbiddenException(AuthMessages.PhoneVerificationRequired)
            : new ForbiddenException();
}

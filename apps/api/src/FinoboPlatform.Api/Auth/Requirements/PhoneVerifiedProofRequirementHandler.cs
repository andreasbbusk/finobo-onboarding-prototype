using FinoboPlatform.Api.Http;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using Microsoft.AspNetCore.Authorization;

namespace FinoboPlatform.Api.Auth.Requirements;

/// <summary>Establishes the onboarding cookie's proof. See <c>docs/api/shared/proof-chain.md</c>.</summary>
// Absent, forged and expired all fail alike, so a caller cannot tell which it was.
internal sealed class PhoneVerifiedProofRequirementHandler
    : AuthorizationHandler<PhoneVerifiedProofRequirement>
{
    /// <inheritdoc/>
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PhoneVerifiedProofRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Resource is HttpContext http && Presented(http) is { } presented)
        {
            http.RequestServices.GetRequiredService<PhoneVerifiedProofContext>().Establish(presented);
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }

    private static PhoneVerifiedProof? Presented(HttpContext http)
    {
        if (http.Request.Cookies[OnboardingCookies.PhoneVerified] is not { Length: > 0 } token)
        {
            return null;
        }

        var presented = http.RequestServices.GetRequiredService<IPhoneVerifiedProofReader>().Read(token);
        var now = http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();

        return presented is not null && presented.ExpiresAt > now ? presented : null;
    }
}

using System.Security.Claims;
using System.Text.Encodings.Web;
using FinoboPlatform.Api.Auth.Requirements;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Core.ServiceTokens.Verification;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace FinoboPlatform.Api.Auth.Schemes;

/// <summary>Authenticates a machine caller's service token. See <c>docs/api/shared/service-tokens.md</c>.</summary>
// The ticket carries no claims, so nothing downstream can mistake a machine caller for a person.
internal sealed class ServiceTokenSchemeHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>Verifies the presented secret against the endpoint's declared purpose.</summary>
    /// <exception cref="InvalidOperationException">The endpoint declared this scheme and no purpose.</exception>
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (PurposeOf(Context) is not { } purpose || BearerToken.Presented(Request) is not { } presented)
        {
            return AuthenticateResult.NoResult();
        }

        // Not a constructor dependency: the store behind it exists only where a connection string does.
        var verifier = Context.RequestServices.GetRequiredService<ServiceTokenVerifier>();

        // Every refusal answers alike so the scheme cannot be used as an oracle.
        return await verifier.VerifyAsync(purpose, presented, Context.RequestAborted)
            ? AuthenticateResult.Success(Ticket())
            : AuthenticateResult.Fail("The presented service token did not verify.");
    }

    private AuthenticationTicket Ticket() =>
        new(new ClaimsPrincipal(new ClaimsIdentity(Scheme.Name)), Scheme.Name);

    // A default purpose would be a bypass, so a service-token endpoint without one throws.
    // Null otherwise: this scheme is the ambient default on a host that registers only it.
    /// <exception cref="InvalidOperationException">The endpoint named this scheme and no purpose.</exception>
    private static ServiceTokenPurpose? PurposeOf(HttpContext context)
    {
        var endpoint = context.GetEndpoint();

        if (endpoint?.Metadata.GetMetadata<ServiceTokenPurposeMetadata>() is { } declared)
        {
            return declared.Purpose;
        }

        return Declares(endpoint, PlatformPolicies.ServiceToken)
            ? throw new InvalidOperationException(
                "The service-token scheme ran on an endpoint that declared no purpose.")
            : null;
    }

    private static bool Declares(Endpoint? endpoint, string policy) =>
        endpoint?.Metadata
            .GetOrderedMetadata<IAuthorizeData>()
            .Any(authorize => string.Equals(authorize.Policy, policy, StringComparison.Ordinal)) == true;
}

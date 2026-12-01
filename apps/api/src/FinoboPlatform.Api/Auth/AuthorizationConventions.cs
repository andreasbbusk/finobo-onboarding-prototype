using FinoboPlatform.Api.Auth.Requirements;
using FinoboPlatform.Core.ServiceTokens;

namespace FinoboPlatform.Api.Auth;

/// <summary>Endpoint credential requirements, each one authorization policy; order does not matter.</summary>
internal static class AuthorizationConventions
{
    /// <summary>Requires a customer token the tenant's metadata validates.</summary>
    internal static TBuilder RequireAuth<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder => builder.Require(PlatformPolicies.Authenticated);

    /// <summary>Requires a signed, unexpired phone-verified proof cookie.</summary>
    internal static TBuilder RequirePhoneVerifiedProof<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder => builder.Require(PlatformPolicies.PhoneVerifiedProof);

    /// <summary>Requires an active service token for <paramref name="purpose"/>; attaches no user identity.</summary>
    // Pair with a rate-limit policy: the scheme hits the database on every request.
    internal static TBuilder RequireServiceToken<TBuilder>(this TBuilder builder, ServiceTokenPurpose purpose)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Add(endpoint => endpoint.Metadata.Add(new ServiceTokenPurposeMetadata(purpose)));

        return builder.Require(PlatformPolicies.ServiceToken);
    }

    private static TBuilder Require<TBuilder>(this TBuilder builder, string policy)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.RequireAuthorization(policy);
    }
}

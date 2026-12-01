
namespace FinoboPlatform.Api.Auth;

/// <summary>Endpoint credential requirements, each one authorization policy; order does not matter.</summary>
internal static class AuthorizationConventions
{
    /// <summary>Requires a signed, unexpired phone-verified proof cookie.</summary>
    internal static TBuilder RequirePhoneVerifiedProof<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder => builder.Require(PlatformPolicies.PhoneVerifiedProof);

    private static TBuilder Require<TBuilder>(this TBuilder builder, string policy)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.RequireAuthorization(policy);
    }
}

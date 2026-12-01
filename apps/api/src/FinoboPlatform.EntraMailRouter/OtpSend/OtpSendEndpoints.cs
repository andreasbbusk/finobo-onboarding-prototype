using FinoboPlatform.EntraMailRouter.Authentication;
using FinoboPlatform.EntraMailRouter.OtpSend.Requests;
using Microsoft.AspNetCore.Mvc;

namespace FinoboPlatform.EntraMailRouter.OtpSend;

/// <summary>The route the custom authentication extension's target URL names.</summary>
internal static class OtpSendEndpoints
{
    /// <summary>The path after the router's host in the extension's target URL.</summary>
    internal const string Route = "/otp-send";

    /// <summary>Maps the callout behind the Authentication Events policy.</summary>
    internal static void MapOtpSend(this IEndpointRouteBuilder endpoints) =>
        endpoints
            .MapPost(
                Route,
                ([FromBody] OtpSendRequest request, [FromServices] OtpSendHandler handler) => handler.HandleAsync(request))
            .RequireAuthorization(AuthenticationEventsCaller.Policy);
}

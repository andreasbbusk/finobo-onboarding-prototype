using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.HubSpot;
using FinoboPlatform.Api.Modules.Otp.Requests;
using FinoboPlatform.Api.Modules.Otp.Responses;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Otp;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FinoboPlatform.Api.Modules.Otp;

/// <summary>
/// The OTP module's HTTP surface: request a code, and prove you received it. See
/// <c>docs/api/modules/otp.md</c>.
/// </summary>
internal static class OtpEndpoints
{
    /// <summary>Maps <c>POST /otp/send</c> and <c>POST /otp/verify</c>.</summary>
    internal static void MapOtpEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var otp = app.MapGroup(OtpRoutes.Otp).WithTags(OtpRoutes.Tag);

        otp.MapPost(OtpRoutes.Send, SendAsync)
            .WithName(OtpRoutes.SendOperation)
            .RequireRateLimiting(RateLimits.OtpSend.Name);

        otp.MapPost(OtpRoutes.Verify, VerifyAsync)
            .WithName(OtpRoutes.VerifyOperation)
            .RequireRateLimiting(RateLimits.OtpVerify.Name);
    }

    private static async Task<Ok<SendOtpResponse>> SendAsync(
        SendOtpRequest body,
        OtpService otp,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);

        var sent = await otp.SendAsync(body.Phone, cancellationToken);

        return TypedResults.Ok(SendOtpResponse.From(sent));
    }

    private static async Task<Ok<VerifyOtpResponse>> VerifyAsync(
        VerifyOtpRequest body,
        HttpContext http,
        OtpService otp,
        IHubSpotUpload upload,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(upload);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        // A missing cookie goes through as null, so "no challenge" and "wrong code" answer alike.
        var phoneProof = otp.Verify(
            http.Request.Cookies[OnboardingCookies.OtpChallenge],
            body.Code);

        if (body.Lead is { } lead)
        {
            await MarketingConsentGate.WriteAsync(
                lead.Contact.Consents,
                loggerFactory,
                () => upload.RecordVerifiedPhoneAsync(lead.Contact.Email, phoneProof.Phone));
        }

        return TypedResults.Ok(VerifyOtpResponse.From(phoneProof));
    }
}

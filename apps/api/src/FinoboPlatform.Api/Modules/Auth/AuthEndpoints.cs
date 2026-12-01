using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Modules.Auth.Requests;
using FinoboPlatform.Api.Modules.Auth.Responses;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FinoboPlatform.Api.Modules.Auth;

/// <summary>The auth module's HTTP surface. See <c>docs/api/modules/auth.md</c>.</summary>
internal static class AuthEndpoints
{
    /// <summary>Maps the auth routes under <c>/auth</c>.</summary>
    internal static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var auth = app.MapGroup(AuthRoutes.Auth).WithTags(AuthRoutes.Tag);

        MapUnauthenticated(auth);
        MapSessionScoped(auth);
    }

    // Refresh is not rate limited; see docs/api/modules/auth.md.
    /// <summary>The endpoints a caller reaches with no session — they are how one is obtained.</summary>
    private static void MapUnauthenticated(RouteGroupBuilder auth)
    {
        auth.MapPost(AuthRoutes.Login, LogInAsync)
            .WithName(AuthRoutes.LoginOperation)
            .RequireRateLimiting(RateLimits.Login.Name);

        auth.MapPost(AuthRoutes.SignUp, SignUpAsync)
            .WithName(AuthRoutes.SignUpOperation)
            .RequireRateLimiting(RateLimits.Signup.Name);

        // The same policy as POST /auth/signup: both open a registration and mail a code.
        auth.MapPost(AuthRoutes.SignUpWithInvite, SignUpWithInviteAsync)
            .WithName(AuthRoutes.SignUpWithInviteOperation)
            .RequireRateLimiting(RateLimits.Signup.Name);

        auth.MapPost(AuthRoutes.SignUpConfirm, ConfirmSignUpAsync)
            .WithName(AuthRoutes.ConfirmSignUpOperation)
            .RequireRateLimiting(RateLimits.ConfirmSignUp.Name);

        // No session exists until the code is redeemed, so the flow id is the credential.
        auth.MapPost(AuthRoutes.VerifyEmail, VerifyEmailAsync)
            .WithName(AuthRoutes.VerifyEmailOperation)
            .RequireRateLimiting(RateLimits.VerifyEmail.Name);

        auth.MapPost(AuthRoutes.ForgotPassword, ForgotPasswordAsync)
            .WithName(AuthRoutes.ForgotPasswordOperation)
            .RequireRateLimiting(RateLimits.ForgotPassword.Name);

        // The caller could not sign in, so the flow id and the mailed code are the credential.
        auth.MapPost(AuthRoutes.ForgotPasswordConfirm, ConfirmPasswordResetAsync)
            .WithName(AuthRoutes.ConfirmPasswordResetOperation)
            .RequireRateLimiting(RateLimits.ConfirmPasswordReset.Name);

        auth.MapPost(AuthRoutes.Refresh, RefreshAsync)
            .WithName(AuthRoutes.RefreshOperation);
    }

    /// <summary>The signed-in endpoints.</summary>
    private static void MapSessionScoped(RouteGroupBuilder auth)
    {
        auth.MapGet(AuthRoutes.Me, MeAsync)
            .WithName(AuthRoutes.MeOperation)
            .RequireAuth();

        auth.MapPost(AuthRoutes.SignOutAll, SignOutAllAsync)
            .WithName(AuthRoutes.SignOutAllOperation)
            .RequireAuth();

        auth.MapPatch(AuthRoutes.Email, UpdateEmailAsync)
            .WithName(AuthRoutes.UpdateEmailOperation)
            .RequireRateLimiting(RateLimits.UpdateEmail.Name)
            .RequireAuth();

        auth.MapPost(AuthRoutes.EmailConfirmCurrent, ConfirmCurrentEmailAsync)
            .WithName(AuthRoutes.ConfirmCurrentEmailOperation)
            .RequireRateLimiting(RateLimits.ConfirmEmailChange.Name)
            .RequireAuth();

        auth.MapPost(AuthRoutes.EmailConfirm, ConfirmEmailChangeAsync)
            .WithName(AuthRoutes.ConfirmEmailChangeOperation)
            .RequireRateLimiting(RateLimits.ConfirmEmailChange.Name)
            .RequireAuth();

        auth.MapPatch(AuthRoutes.Phone, UpdatePhoneAsync)
            .WithName(AuthRoutes.UpdatePhoneOperation)
            .RequireRateLimiting(RateLimits.UpdatePhone.Name)
            .RequireAuth();

        auth.MapPost(AuthRoutes.PhoneConfirm, ConfirmPhoneChangeAsync)
            .WithName(AuthRoutes.ConfirmPhoneChangeOperation)
            .RequireRateLimiting(RateLimits.ConfirmPhoneChange.Name)
            .RequireAuth();

        auth.MapPatch(AuthRoutes.Password, UpdatePasswordAsync)
            .WithName(AuthRoutes.UpdatePasswordOperation)
            .RequireAuth();
    }

    private static async Task<Ok<LoginResponse>> LogInAsync(
        LoginRequest body,
        AuthService auth,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);

        var authentication = await auth
            .LogInAsync(body.Email, body.Password, cancellationToken);

        return TypedResults.Ok(LoginResponse.From(authentication));
    }

    // 202 with the flow id: no account exists until the code is redeemed (D128, D185).
    // The string overload is the one that tolerates a null location.
    private static async Task<Accepted<SignUpResponse>> SignUpAsync(
        SignUpRequest body,
        Registration registrations,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(registrations);

        var flowId = await registrations
            .SignUpAsync(new RegistrationContact(body.Email, body.FirstName, body.LastName), cancellationToken);

        return TypedResults.Accepted((string?)null, new SignUpResponse(flowId));
    }

    // 202 like POST /auth/signup; the body carries the masked address, never the address itself.
    private static async Task<Accepted<SignUpWithInviteResponse>> SignUpWithInviteAsync(
        SignUpWithInviteRequest body,
        InviteRegistration registrations,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(registrations);

        var started = await registrations.SignUpAsync(body.InviteToken, body.LastName, cancellationToken);

        return TypedResults.Accepted(
            (string?)null,
            new SignUpWithInviteResponse(started.FlowId, started.MaskedEmail));
    }

    // No Location: the account has no addressable URL. The string overload tolerates a null one.
    private static async Task<Created<ConfirmSignUpResponse>> ConfirmSignUpAsync(
        ConfirmSignUpRequest body,
        Registration registrations,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(registrations);

        var confirmed = await registrations
            .ConfirmAsync(body.FlowId, body.Code, cancellationToken);

        return TypedResults.Created((string?)null, ConfirmSignUpResponse.From(confirmed.Granted));
    }

    // The same 202 and body shape whether or not the address has an account.
    // The string overload is the one that tolerates a null location.
    private static async Task<Accepted<ForgotPasswordResponse>> ForgotPasswordAsync(
        ForgotPasswordRequest body,
        PasswordReset resets,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(resets);

        var flowId = await resets.StartAsync(body.Email, cancellationToken);

        return TypedResults.Accepted((string?)null, new ForgotPasswordResponse(flowId));
    }

    // 200 with a fresh session: the reset revoked every session the account held (D147, D138).
    private static async Task<Ok<ConfirmPasswordResetResponse>> ConfirmPasswordResetAsync(
        ConfirmPasswordResetRequest body,
        PasswordReset resets,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(resets);

        var authentication = await resets
            .ConfirmAsync(body.FlowId, body.Code, body.Password, cancellationToken);

        return TypedResults.Ok(ConfirmPasswordResetResponse.From(authentication));
    }

    private static async Task<Ok<RefreshResponse>> RefreshAsync(
        RefreshRequest body,
        AuthService auth,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);

        var authentication = await auth.RefreshAsync(body.RefreshToken, cancellationToken);

        return TypedResults.Ok(RefreshResponse.From(authentication));
    }

    // The address comes from the person row: the customer token carries no email claim (D149).
    private static async Task<Ok<MeResponse>> MeAsync(
        IAuthContext auth,

        // Explicit: the openapi.json build host has no persistence, so it would infer a body.
        [FromServices] IPersonContactLookup people,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auth);
        ArgumentNullException.ThrowIfNull(people);

        var accountId = CallerId.Of(auth);
        var contact = await people.FindContactAsync(accountId, cancellationToken);

        return TypedResults.Ok(MeResponse.From(accountId, contact?.Email));
    }

    private static async Task<NoContent> SignOutAllAsync(
        IAuthContext caller,
        AuthService auth,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);

        await auth.SignOutAllAsync(CallerId.Of(caller), cancellationToken);

        return TypedResults.NoContent();
    }

    // 202, not 204: nothing has changed until both codes are confirmed (D146, D189). The string
    // overload is the one that accepts a null location.
    private static async Task<Accepted<UpdateEmailResponse>> UpdateEmailAsync(
        UpdateEmailRequest body,
        IAuthContext caller,
        EmailChange emailChange,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(emailChange);

        var flowId = await emailChange
            .StartAsync(CallerId.Of(caller), body.Email, cancellationToken);

        return TypedResults.Accepted((string?)null, new UpdateEmailResponse(flowId));
    }

    // 202, not 204: nothing has changed until the new address's code is confirmed too (D189).
    // The string overload is the one that accepts a null location.
    private static async Task<Accepted> ConfirmCurrentEmailAsync(
        ConfirmEmailChangeRequest body,
        IAuthContext caller,
        EmailChange emailChange,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(emailChange);

        await emailChange
            .ConfirmCurrentAsync(CallerId.Of(caller), body.FlowId, body.Code, cancellationToken);

        return TypedResults.Accepted((string?)null);
    }

    private static async Task<NoContent> ConfirmEmailChangeAsync(
        ConfirmEmailChangeRequest body,
        IAuthContext caller,
        EmailChange emailChange,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(emailChange);

        await emailChange
            .ConfirmAsync(CallerId.Of(caller), body.FlowId, body.Code, cancellationToken);

        return TypedResults.NoContent();
    }

    // 202: nothing changes until the texted code is confirmed. The string overload accepts a null location.
    private static async Task<Accepted<UpdatePhoneResponse>> UpdatePhoneAsync(
        UpdatePhoneRequest body,
        IAuthContext caller,
        PhoneChange phoneChange,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(phoneChange);

        var flowId = await phoneChange
            .StartAsync(CallerId.Of(caller), body.Phone, cancellationToken);

        return TypedResults.Accepted((string?)null, new UpdatePhoneResponse(flowId));
    }

    private static async Task<NoContent> ConfirmPhoneChangeAsync(
        ConfirmPhoneChangeRequest body,
        IAuthContext caller,
        PhoneChange phoneChange,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(phoneChange);

        await phoneChange
            .ConfirmAsync(CallerId.Of(caller), body.FlowId, body.Code, cancellationToken);

        return TypedResults.NoContent();
    }

    // 200 with a fresh session, not 204: the rotation revokes the caller's own token (D147).
    private static async Task<Ok<UpdatePasswordResponse>> UpdatePasswordAsync(
        UpdatePasswordRequest body,
        IAuthContext caller,
        PasswordRotation passwords,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(passwords);

        var authentication = await passwords
            .RotateAsync(CallerId.Of(caller), body.Password, cancellationToken);

        return TypedResults.Ok(UpdatePasswordResponse.From(authentication));
    }

    private static async Task<NoContent> VerifyEmailAsync(
        VerifyEmailRequest body,
        Registration registrations,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(registrations);

        await registrations.ResendCodeAsync(body.FlowId, cancellationToken);

        return TypedResults.NoContent();
    }
}

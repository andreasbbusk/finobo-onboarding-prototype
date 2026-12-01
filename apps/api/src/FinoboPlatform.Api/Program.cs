using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Database;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Http.RequestBodyLimit;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.HubSpot;
using FinoboPlatform.Api.Modules.Address;
using FinoboPlatform.Api.Modules.Calculators;
using FinoboPlatform.Api.Modules.Meetings;
using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.Api.Modules.Otp;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Sms;
using FinoboPlatform.Api.Telemetry;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;

var builder = WebApplication.CreateBuilder(args);

// Logging first: it clears the default providers, and Sentry adds one of its own that
// has to survive. Beyond that, only a TryAdd replacement has to precede the module it
// replaces — see docs/api/shared/README.md.
builder.AddPlatformLogging();
builder.AddPlatformSentry();
builder.AddPlatformAnalytics();
builder.AddPlatformTrustedProxy();
builder.AddPlatformRateLimiting();
builder.AddPlatformRequestBodyLimit();
builder.AddPlatformErrorHandling();
builder.AddPlatformOpenApi();
builder.AddPlatformRequestValidation();
builder.AddPlatformIdentity();
var databaseRegistered = builder.AddPlatformDatabase();
builder.AddPlatformSms();
builder.AddPlatformHubSpot();

builder.AddOtpModule();
builder.AddCalculatorsModule();
builder.AddOnboardingModule(databaseRegistered);
builder.AddAddressModule();
builder.AddMeetingsModule();

var app = builder.Build();

// One sequence, shared with the test hosts that exercise it. The order is
// load-bearing and is stated once, in PlatformPipeline.
app.UsePlatformPipeline();

// Unguarded and free of the database, so the Azure path and the ingress probe both
// have a route that answers on a host with nothing configured.
//
// TypedResults rather than Results: the emitter reads the response type off the
// signature, and an untyped IResult publishes a 200 with no schema — which would leave
// response validation with nothing to validate.
app.MapGet(HealthRoute.Path, () => TypedResults.Ok(new HealthResponse("ok")))
    .WithName("getHealth")
    .WithTags("health");

app.MapOtpEndpoints();
app.MapAddressEndpoints();
app.MapOnboardingEndpoints();
app.MapMeetingsEndpoints();

// Last: it claims every route the real endpoints did not, which is also how a known
// path reached with the wrong method gets the 404 envelope instead of a bare 405.
app.MapPlatformNotFound();

app.Run();

/// <summary>The liveness answer. Needs no credential and touches no database.</summary>
/// <param name="Status">Always <c>ok</c>. A host that cannot answer does not answer at all.</param>
internal sealed record HealthResponse(string Status);

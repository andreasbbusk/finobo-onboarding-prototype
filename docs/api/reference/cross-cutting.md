# Cross-cutting: what belongs to no single feature

The cross-cutting reference is **one document per feature**, each carrying its own
measurements, traps and decisions beside its own diagram, in
[`docs/api/shared/`](../shared/README.md). This page holds only the two
things that belong to none of them.

| Feature | Where its reference lives |
| ------- | ------------------------- |
| The error envelope, the codes, `details`, and what the framework does not do for you | [`errors.md`](../shared/errors.md) |
| Auth guards, the service-token credential, the null-object identity | [`auth-guards.md`](../shared/auth-guards.md) |
| Rate limiting, the policies, decision N7 | [`rate-limiting.md`](../shared/rate-limiting.md) |
| The request-body limit | [`shared/README.md`](../shared/README.md#the-request-body-limit) |
| The trusted-proxy client IP and the spoofing hole | [`client-ip.md`](../shared/client-ip.md) |
| Sentry, the PII scrubber, the 4xx seam | [`sentry/README.md`](../shared/telemetry/sentry/README.md) |
| Logging, the request log, the 4xx warning line | [`logging.md`](../shared/telemetry/logging.md) |
| PostHog | [`analytics.md`](../shared/telemetry/analytics.md) |

The pipeline order, the startup order and where the code lives are in
[`shared/README.md`](../shared/README.md), because they are properties
of the composition rather than of any stage in it.

**Why one tier and not two.** Every subject above used to have a short page here *and*
a long section in a single 395-line reference. The same fact then had two homes, and
each time one was corrected the other went stale — the framework log filter, the
per-replica OTP quota and the `AddPlatformLogging`-before-`AddPlatformSentry` ordering
were each stated in two or three places, with at least one copy wrong. A document
splits by **subject** when it outgrows 200-300 lines, never into a shallow half and a
deep half.

## Host construction runs during `dotnet build`

This is the trap that reaches every feature's wiring, which is why it is here rather
than in one of them.

Build-time OpenAPI generation boots this application:
`Microsoft.Extensions.ApiDescription.Server` runs `dotnet-getdocument`, which
reflection-invokes `Program.<Main>$` and therefore `app.Run()`. So **any throw during
host construction fails `dotnet build`, not just `dotnet run`** — and it does so with
no `ASPNETCORE_ENVIRONMENT` set, therefore in **Production**, measured. A "fail fast in
Production" rule keyed on the environment name would consequently fail every cold
build.

**An `IHostedService` is not off that path**, and this paragraph used to imply it was.
Document generation *starts* the host, so `Host.StartAsync` runs every registered
hosted service during `dotnet build`; measured 2026-08-23, an unconditional one that
throws fails the build with **18 errors**. A hosted service defers work past DI
construction, not past the build.

What keeps a cold build green is that each startup dependency is **gated on being
configured**, not that its check is deferred:

| Wiring | Gate |
| ------ | ---- |
| `ConnectedRoleStartupCheck` | registered only inside `AddPlatformDatabase`'s connection-string check |
| The Sentry SDK | `options.Dsn ??= SentryConstants.DisableSdkDsnValue`, so a missing DSN stands the SDK down instead of throwing |
| The onboarding proof secret | optional for the same reason; a route declaring the proof guard then fails to resolve its reader, loudly |
| `ServiceBusUploadProcessor` | registered only inside `AddHubSpotUpload`'s check for both queue settings and a HubSpot access token |
| `ConsultantSync` | the same check, and both Graph keys set |
| `UnclaimedCasePurge` | registered by `AddOnboardingModule` only where `AddPlatformDatabase` returned that it registered persistence |
| `BankListRefresh`'s daily run | the same gate as the purge |
| `MeetingFreeTimesRefresh` | registered only inside `AddPlatformMeetingsGraph`'s check for both Graph keys |

The gate is the load-bearing part. The long form of this trap is in
[the toolchain page](toolchain.md#the-build-starts-the-host).

**A module service is registered through a factory, not by implementation type**, and
that is the same trap seen from the container's side. `ValidateOnBuild` inspects every
descriptor whose implementation type it can see and resolves its constructor
parameters, so a service registered as `AddScoped<AddressService>()` makes the
container demand `IEnrichmentCache` — which exists only where a connection string
does. Wired plainly, `dotnet run` against no database fails to *start*; through a
factory the missing dependency surfaces on a request to the one endpoint that needs
it. `address`, `person` and `otp` are all registered this way for that reason, and
rewriting one of them as a plain open-generic registration is a change that builds and
tests clean and then breaks a database-free `dotnet run`.

## Testing per-request behaviour

Middleware needs subjects the product does not supply: a route that throws each of the
error codes, a route that carries `details`, a route that binds a body, and one route
per rate-limit policy. `PlatformTestHost` in `FinoboPlatform.ContractTests` supplies
them — a `TestServer` host built from the same wiring extensions `Program.cs` calls,
with probe endpoints the suite owns.

**What a probe proves is that the middleware produces the right envelope and that the
limiter enforces the right number — not that any real endpoint reaches them.** That
second claim belongs to the module suites, and reading a green probe as covering it is
the mistake this paragraph exists to prevent.

Three hosts, and the split matters:

| Host | Subject |
| ---- | ------- |
| `PlatformTestHost` | the cross-cutting pipeline, configurable at wiring time |
| `OpenApiProbeHost` | the contract pipeline in isolation — the same pattern applied to schemas instead of middleware |
| `PlatformApiHost` (`WebApplicationFactory<Program>`) | claims about what the real application publishes and maps |

All three share the `platform-host` xunit collection, because the Sentry SDK owns a
process-global hub.

**Not `WebApplicationFactory` for the middleware host.** Its configuration callbacks
are applied while the host is being *built*, so a factory-based test cannot vary the
settings the pipeline reads at wiring time. The cost is that the test host repeats the
`Program.cs` pipeline rather than reusing it, and the two can drift — which is what
`PlatformPipeline` and `PipelineCompositionTests` exist to bound; see
[`auth-guards.md`](../shared/auth-guards.md).

Two traps in this area cost time and are worth knowing.

- **`WebApplication` mounts the developer exception page in Development**, which
  handles a throw before Sentry's middleware can see it. A capture test that only
  asserted "an envelope was sent" passed on the *transaction* envelope while
  capturing no error at all. The provocation runs in `Staging`.
- **`TestServer` leaves `Connection.RemoteIpAddress` null**, so a middleware ahead
  of the forwarded headers has to set it for a test to have a connection address
  to distinguish from a forwarded one.

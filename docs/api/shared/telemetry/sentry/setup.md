# Initialization, and the DSN that must not throw

`AddPlatformSentry` calls `UseSentry` on the web host, so the SDK is initialised while
the host is built and its middleware goes in at the front of the pipeline. The DSN and
the diagnostic switches come from the `Sentry` configuration section; only what must
not be reconfigurable is assigned in code.

**A DSN nobody supplied disables the SDK; it does not fail the host.** Left to the
SDK, a missing DSN throws out of `builder.Build()` — and that is a *build* failure,
not a startup one, because build-time OpenAPI generation boots this application (see
[the reference](../../../reference/cross-cutting.md#host-construction-runs-during-dotnet-build)).
A "fail fast in Production" rule keyed on the environment name would consequently fail
every cold build, which is why there is no such rule: `options.Dsn ??=
SentryConstants.DisableSdkDsnValue` in `PlatformSentryOptions`, and the empty DSN is
the SDK's own documented way to stand down. A DSN that *was* supplied still wins. For
errors that includes one under `SENTRY_DSN`, which the SDK re-resolves for itself when `Dsn`
is empty; the OTLP exporters read only `Dsn`, so neither host sends spans or log lines on such a DSN. `SentryPipelineTests` pins both directions, and clears `SENTRY_DSN` while it
does — the devcontainer exports it empty, which is itself the disable value, so a test
that left it alone would pass locally and fail in CI.

## Worth knowing

- **Every Azure environment reports.** `bicep/api.bicep` sets `Sentry__Dsn` for dev, staging
  and prod alike; `Environment` is the host environment lower-cased, so the three stay apart.
  Azure dev reports as `development`, staging as `staging`, prod as `production`. A pull request
  preview runs as `Development`, so it reports as `development` beside dev. Local runs set
  `Sentry:Environment` in the example file, which the SDK binds before that default applies, and
  report as `local`.
- **Every deploy is a release.** `publish-image.yml` builds the API and router images with
  `SENTRY_RELEASE` set to their image tag, so every event and span carries the commit the image was
  built from, and Sentry creates the release from the first event that names it. No workflow creates
  releases. Dev, staging and prod run the images staging built, so they name that commit, a
  rollback the commit its images were built from, and a preview
  `pr-<N>-<sha>`. Nothing sets `Sentry:Release`, which would win over the variable. A
  `Sentry--Release` vault secret would set it for the API, which loads every vault secret but the
  connection string. A container app setting named `SENTRY_RELEASE` would override the image's. A
  local run, and an image built without the argument, report the entry assembly's name, never a
  semver release ([alerts](alerts.md)).
- **No DSN means the SDK initializes disabled**, so `dotnet run` sends only where the developer's
  `appsettings.Development.json` names one, and reports as `local`. Test hosts never send to it. The
  API project does not copy that file into its output, so no test project's output holds it, and
  `PlatformApiHost` blanks `Sentry:Dsn`, because `WebApplicationFactory` reads the source project's
  copy. Only the tests that inject a DSN and a capturing transport send, to the capture.
- **The web reports and samples the same way.** Every web image runs `NODE_ENV=production`,
  so it names its environment by host (`app-hosts.ts`), in the browser and from `WEB_APP_URL`
  on the server: `production`, `staging`, `development` for dev and previews, and `local` on
  `localhost`. Its release is the tag its image was built under, inlined at build time, so the
  browser and the server name the same one. It samples every trace in every environment. Its
  server drops an incoming `sentry-trace` and `baggage` before Sentry reads them, so a caller
  cannot pick the trace or force sampling, and passes its own trace to the API on every call. The
  browser SDK sends no trace headers, so a browser error shares no trace with the API calls behind
  it.
- **`AddPlatformLogging` runs before `AddPlatformSentry`**, because logging clears the
  provider list and Sentry registers a logger provider that has to survive it.

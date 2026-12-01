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
does, because an empty `SENTRY_DSN` is itself the disable value and a test that left it alone would
depend on the machine.

## Worth knowing

- **Reporting needs a DSN.** `Sentry:Dsn` is empty in the prototype, so nothing is sent. `Environment` is
  the host environment lower-cased (`prototype` in the hosted one); `Sentry:Environment` overrides it,
  which the example settings file does with `local`.
- **A release is whatever `SENTRY_RELEASE` names.** Nothing sets it in the repo, so a run reports the
  entry assembly's name, never a semver release. `Sentry:Release` would win over the variable.
- **No DSN means the SDK initializes disabled**, so `dotnet run` sends only where the developer's
  `appsettings.Development.json` names one, and reports as `local`. Test hosts never send to it. The
  API project does not copy that file into its output, so no test project's output holds it, and
  `PlatformApiHost` blanks `Sentry:Dsn`, because `WebApplicationFactory` reads the source project's
  copy. Only the tests that inject a DSN and a capturing transport send, to the capture.
- **The web reports and samples the same way.** It names its environment by host (`app-hosts.ts`), in the
  browser and from `WEB_APP_URL` on the server, and reports only with `VITE_SENTRY_DSN` set. It samples
  every trace. Its server drops an incoming `sentry-trace` and `baggage` before Sentry reads them, so a
  caller cannot pick the trace or force sampling, and passes its own trace to the API on every call. The
  browser SDK sends no trace headers, so a browser error shares no trace with the API calls behind it.
- **`AddPlatformLogging` runs before `AddPlatformSentry`**, because logging clears the
  provider list and Sentry registers a logger provider that has to survive it.

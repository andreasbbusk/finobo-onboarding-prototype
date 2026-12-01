# The container image

What the image is built from, why the runtime base is the `-extra` one, and how a commit
becomes a running revision. The image is [`apps/api/Dockerfile`](../../../apps/api/Dockerfile);
[`publish-image.yml`](../../../.github/workflows/publish-image.yml) builds it and
[`deploy-app.yml`](../../../.github/workflows/deploy-app.yml) runs it by deploying
`bicep/api.bicep`, the one template that names an image. The branch model behind the releases
is in [`docs/build-infra.md`](../../build-infra.md).

Two stages, the SDK to build and chiselled ASP.NET to run, non-root, port 8080, `GET /health`.
Nothing in it is environment-specific: the same image runs in dev, staging and prod, and only
the manifest a Bicep deployment pins differs.

## The runtime base is `chiseled-extra`, and it is not about size

`mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled` and the same tag with `-extra` differ by
57 MB for this image, and the smaller one is a behaviour change, not a saving. The plain
chiselled base carries no ICU and sets `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=true`, so .NET
starts in globalization-invariant mode:

| | `chiseled` | `chiseled-extra` |
| --- | --- | --- |
| `CultureInfo.GetCultureInfo("da-DK")` | throws `CultureNotFoundException` | `dansk (Danmark)` |
| `1234.5` formatted as `da-DK` | — | `1.234,5` |
| `TimeZoneInfo` for `Europe/Copenhagen` | not found | `+01:00` |
| `GET /health` | **200** | 200 |

The last row is the one to remember. Invariant mode fails neither startup nor the probe; it
fails on whichever request first asks for a Danish culture or a time zone, which for a Danish
consumer-credit API is worse than not starting. Every call site in the C# passes
`CultureInfo.InvariantCulture`, which is a different statement from the process-wide switch:
the switch also governs what Npgsql can do with time zones.

## What goes into the build context

The context is `apps/api`, and **`.editorconfig` has to be in it.** Its path-scoped sections are
the only place `CA1716` and `CA1861` are turned off for the generated EF scaffold
(`Persistence/PlatformDbContext.cs`, `Persistence/Entities/*.cs`), which may not be edited to
satisfy an analyzer, and warnings are errors in this solution. `Directory.Build.props`,
`Directory.Build.targets` and `Directory.Packages.props` are there for the same reason: the
target framework, warnings-as-errors, the host-agnostic reference guard and every package
version live in them. `pii-redaction.json` is copied too: `FinoboPlatform.Infrastructure` embeds
the [redaction rules](../shared/telemetry/sentry/pii-scrubber.md#the-pii-scrubber-is-the-load-bearing-part), so every
image that builds it, the schema runner's and the isolation suite's included, fails without them.

## What the image does not do

- **It does not generate `openapi.json`.** The project writes it on every build, two
  directories up; in a container that output is thrown away with the build stage, so the
  publish passes `-p:OpenApiGenerateDocumentsOnBuild=false`. The committed document is gated
  in CI.
- **It declares no `HEALTHCHECK`.** The runtime base has no shell to run one, and
  [`bicep/modules/container-app.bicep`](../../../bicep/modules/container-app.bicep) points the
  startup, readiness and liveness probes at `GET /health` on 8080.
- **It carries no configuration.** `.dockerignore` excludes `appsettings.Development.json`,
  which holds a local database password and the trusted-proxy secret. In Azure the container
  app sets `ASPNETCORE_ENVIRONMENT`, `ASPNETCORE_HTTP_PORTS`, `AZURE_CLIENT_ID`, `KeyVault__Uri`
  and the non-secret settings in `api.bicep`, and the API reads its secrets from the vault.

**It starts with nothing configured, on purpose.** `GET /health` is mapped before any guard and
touches no database, and persistence is wired only where a connection string is present, so
the image starts, reports `Production` and answers `{"status":"ok"}` with no configuration at
all. That is why a green `/health` proves the image, the registry, the identity and the probes,
and nothing about the product.

## How a commit becomes a running revision

The image is a Bicep parameter, and nothing in this design calls `az containerapp update`
(D90). One command moves the running revision:

```
az deployment group create \
  --resource-group rg-<env>-platform \
  --template-file bicep/api.bicep \
  --parameters environmentName=<env> containerImageTag=<sha> containerImageDigest=sha256:<64 hex>
```

`api.bicep` deploys exactly one thing, the container app, and neither image input has a
default, so a release cannot run without naming one. It references the environment, the runtime
identity and the vault by name, through `bicep/modules/naming.bicep`.

**Nothing else declares the container app**, and that is what makes this safe. ARM has no
`ignore_changes`, so a template asserts every property of what it declares; if an
infrastructure template declared the container app, provisioning an environment would
re-assert whichever image its parameter named and quietly roll a release back. The boundary
is drawn per resource.

**The revision runs the digest, never the tag.** A tag is a mutable name, so a revision that
named one would run whatever it points at when a replica starts. The pipeline resolves the tag
to a manifest, pins the manifest, and carries the tag as the `apiImageTag` **resource** tag —
outside the revision template, so writing it creates no revision — where it answers "which
commit is this?" without deciding anything.

Which event produces which image tag, how dev, staging and prod come to run the same digest and what stops a
release are in [`docs/build-infra.md`](../../build-infra.md#how-a-commit-becomes-a-running-revision).

# The .NET toolchain

The traps in building, testing and configuring `apps/api` that each cost a debugging session
to find. [`apps/api/AGENTS.md`](../../../apps/api/AGENTS.md) states each one as a rule, in a
line. This page explains how each trap shows itself and why the rule holds. Read the section
before you change the setting it explains.

## `dotnet test` and the working directory

xunit.v3 runs on Microsoft.Testing.Platform, and the .NET 10 SDK removed the VSTest bridge. The
opt-in is `"test": { "runner": "Microsoft.Testing.Platform" }` in `apps/api/global.json`. On SDK
10.0.400 the `dotnet.config` form of the same opt-in is not honoured, so it has to stay in
`global.json`. `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio` are the VSTest pair.
`xunit.v3` brings its own runner, and adding either one back brings the failure below back.

`global.json` is found by walking **up** from the working directory. Run from the repo root,
even with the solution path spelled out (`dotnet test apps/api/FinoboPlatform.slnx`), the
opt-in goes unread. The run then fails with *"Testing with VSTest target is no longer
supported"*, or, in a worktree, runs zero tests and exits 5. Both look like a broken test setup
and neither is. The working directory is the variable, so it reproduces at any commit. CI's
`api-test` job sets `working-directory: apps/api` for the same reason.

## IDE0130 and `dotnet format`

`.editorconfig` sets `dotnet_style_namespace_match_folder = true` and IDE0130 to `error`, and
`Directory.Build.props` turns on `EnforceCodeStyleInBuild` and `TreatWarningsAsErrors`. A
namespace out of step with its folder therefore fails `dotnet build` with
`error IDE0130: Namespace "…" does not match folder structure, expected "…"`.

IDE0130 reports **on** the namespace declaration, so a file that declares none presents nothing
to report. The two top-level-statement `Program.cs` files (`Api`, `Tools`) need no exemption for
that reason. The same gap lets a hand-written file with no namespace through: the rule catches
a wrong namespace, never a missing one.

`dotnet format --verify-no-changes` reports the violation and exits 2. Plain `dotnet format`
**crashes** on it with `System.NotSupportedException: Changing document properties is not
supported`, out of `MSBuildWorkspace.TryApplyChanges`. The reason is that IDE0130's code fix
offers to move the file as well as rewrite the namespace, and `MSBuildWorkspace` cannot apply a
move. The message names neither the file nor the namespace, so it reads as a broken toolchain.
On a tree with no violation, `dotnet format` exits 0 and changes nothing.

## The build starts the host

`dotnet build` writes `openapi.json` by running the application:

```mermaid
flowchart LR
  build["dotnet build"] --> getdoc["dotnet-getdocument<br/>(ApiDescription.Server)"]
  getdoc --> main["Program.<Main>$"]
  main --> run["app.Run()"]
  run --> start["Host.StartAsync<br/>every IHostedService"]
```

So anything that throws while the host is built or started fails the **build**, not just
`dotnet run`. It fails with no `ASPNETCORE_ENVIRONMENT` set, which means in Production. An
`IHostedService` is on that path: a throwing hosted service registered unconditionally in
`Program.cs` fails `dotnet build`, with a stack running `HostingAbstractionsHostExtensions.Run`
→ `Host.StartAsync` → the service. MSBuild prints each error twice, so a `grep -c 'error '` over
the output is double the build summary's `Error(s)` count. A hosted service defers work past DI
construction, not past the build.

What keeps a cold build green is that each startup check is **gated on its dependency**.
`AddPlatformDatabase` registers `ConnectedRoleStartupCheck` only inside its connection-string
check, so a build with no connection string never registers it. The gate table is in
[what belongs to no feature](cross-cutting.md#host-construction-runs-during-dotnet-build).

Two consequences for local configuration:

- **`KeyVault__Uri` set during a build** adds the vault configuration provider, which loads
  every secret while the source is added. Document generation then fails with a
  `TimeoutException` unless the vault is reachable and `az login` is current. That is the
  reason local development reads no vault.
- **A connection string exported as a shell variable** reaches the build-time host, so the
  startup checks run during the build, and a database that is not reachable fails the build
  with an Npgsql error before any test runs. `appsettings.Development.json` does not reach
  the build-time host, because that host boots in Production.

## Configuration sources and test hosts

`launchSettings.json` sets process environment variables, and `WebApplication.CreateBuilder`
registers the environment-variable provider after both JSON files. Printing
`builder.Configuration.Sources` lists `appsettings.json`, `appsettings.Development.json`, then
`EnvironmentVariablesConfigurationSource`. The last source wins, so a key set in both files
resolves from the launch profile. A local value that looks stale is one the profile still sets.

An unpinned `WebApplicationFactory<Program>` boots in Development and takes its content root
from `MvcTestingAppManifest.json`, which points at the source project. It therefore reads the
developer's `appsettings.Development.json`, and a connection string there makes
`ConnectedRoleStartupCheck` open a connection during host start. The test then passes or fails
on whether the developer's database is up. Every test host pins `PlatformEnvironments.Test`.

An exported `KeyVault__Uri` opens the vault startup check's gate inside every factory host, and
those hosts carry only test settings, so the check throws with no message that names the
variable. `PlatformApiHost` and `HealthEndpointTests` blank the key with `UseSetting`, which
outranks the process environment.

One gap follows from the pinning: nothing asserts that `dotnet run` against a well-formed
`appsettings.Development.json` starts. Closing it takes an opt-in check that skips when the
local stack is down. An unpinned test would not close it. It would report the developer's
environment as a product failure.

## A DLL hash does not prove your edit compiled in

Two clean builds of unchanged `FinoboPlatform.Core` source can produce different
`FinoboPlatform.Core.dll` hashes. The bytes that differ are all identity fields: the COFF
`TimeDateStamp`, the MVID, the CodeView timestamp, the PDB GUID and the `PdbChecksum`. The IL,
the types and the methods are identical.

The cause is the logging source generator. `Core` references only
`Microsoft.Extensions.Logging.Abstractions`, so its `[LoggerMessage]` methods are expanded by
the runtime's `LoggerMessageGenerator`. That generator writes one `LoggerMessage.g.cs` per
compilation and does not sort the classes in it. The PDB records that file, and a deterministic
build derives the MVID, the PDB GUID and both timestamps from it. The witness is the copy
embedded in the PDB. The copy under `obj/…/generated/` is not a witness, because it can match
across two builds whose PDBs differ. `Api` and `Infrastructure` are stable: both pull
`Microsoft.Extensions.Telemetry.Abstractions` transitively (see their `project.assets.json`),
and its `Microsoft.Gen.Logging` generator supersedes the runtime one and emits classes in order.

An unchanged hash still means nothing recompiled. For the positive case, ask the compiler:
`dotnet build -v n` prints `Skipping target "CoreCompile" because all output files are
up-to-date` when nothing recompiled, and omits the line when something did. For the bytes,
`cmp -l before.dll after.dll | wc -l` separates the two cases. A generator flip touches only
the five fields above, and a real change moves far more.

## Re-creating the tool manifest

`dotnet new tool-manifest` on SDK 10.0.400 writes `dotnet-tools.json` into the current
directory. `dotnet tool restore` looks for it only in `.config/`, so the result is a manifest
that exists and is still ignored. Pass `-o .config`. The committed manifest pins `dotnet-ef`,
which the scaffold drift gate restores and runs.

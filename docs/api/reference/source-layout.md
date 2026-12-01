# The source layout

Why the rules for every project under `apps/api/src/` hold: the folder convention, the
doc-comment convention and the reference rule. The rules themselves are in
[`apps/api/src/AGENTS.md`](../../../apps/api/src/AGENTS.md). A rule without its reason gets
deleted by the next reader, and the carve-outs read as mistakes until you know what they cost.

## The folder convention

**Rule 1, namespace follows the folder.** IDE0130 reports on the namespace declaration, so a
file with no namespace declaration presents nothing to report. The two top-level-statement
`Program.cs` files need no exemption for that reason, and a hand-written file that omits its
namespace gets through. Why plain `dotnet format` cannot fix one is in
[the toolchain](toolchain.md#ide0130-and-dotnet-format).

**Rule 2, folders group by concern.** A `Models/` folder under `Core/Identity/` would absorb its
results and sessions and recreate the flat listing the concern folders replaced. `Failures/`,
`Results/`, `Sessions/` and `Interfaces/` each answer a question a reader arrives with.
`Models/`, `Helpers/` and `Types/` answer none.

**Rule 3, interfaces in an `Interfaces/` subfolder** of the folder they belong to, was René's
call. One project-wide `Interfaces/` bucket would be rule 2's kind-grouping at project scale.
`IIdentityProvider` sits in `Core/Identity/Interfaces/`, beside the session it returns and the
failures it raises. Every interface in `src/` is in `Core` or `Calculator`, as the reference
rule predicts: `Core` owns the ports and `Infrastructure` implements them, and `Calculator`
owns the interfaces its calculation steps vary by.

**Rule 4, the ports outside the `I*Repository` rule**, and why each keeps its name:

| Case | Why the role is arguable | Decision |
| ---- | ------------------------ | -------- |
| `IPersonDirectory`, beside `IPersonRepository` | It maps an auth user id to a person id, while the repository owns person reads and writes. | Keep `Directory`: this is a narrow, context-bound identity lookup rather than the person aggregate repository. |
| `IServiceTokenVerificationStore` and `IServiceTokenAdministrationStore` | Both reach one table through one repository implementation, but the split prevents the web host from resolving mint and revoke operations. | Keep `Store`: the split is a capability boundary; one `ServiceTokenRepository` remains the database implementation. |
| `IOtpAttemptStore` | Its current implementation is in-memory rather than persistent. | Keep `Store`: rule 4 does not apply because this is process memory, not a database port. |
| `IEnrichmentCache` | It is database-backed, but its API and lifetime describe a cache. | Keep `Cache`: expiry and cache-hit semantics are the abstraction even though Postgres stores its entries. |

`ICalculatorRunner` is not a database port either. It orchestrates a use case across the loan
repository, the refinancing Director and run persistence, so it keeps `Runner`. The `Core/Auth`
interfaces are each named for the auth question they answer, not the table they read.

There is no solution-wide suffix rule for `*Service` or `*Extensions` because one mechanical
spelling for either group would rename unrelated roles without preventing an architectural
failure.

**Rule 5, `*Startup.cs`.** The extension methods keep their call-site names so a class can be
renamed without touching a call site. `Infrastructure`'s classes are named for the feature,
while the method carries a `Platform` prefix that exists only to disambiguate the call site, so
renaming them to match buys nothing. `PostHogAnalyticsStartup` cannot be renamed at all:
`FinoboPlatform.Api.Telemetry.PlatformAnalyticsStartup` exists, and both classes publish an
`AddPlatformAnalytics`, so the pair is `CS0104` at any call site that imports both namespaces.

## The doc-comment convention

Every public and internal type and member carries a doc comment, even a `<summary>` that
restates the member's name. The failure this prevents is uneven coverage: "no useless comments"
read as "delete the short ones" leaves paragraphs in one project and nothing in the next. The
why-only rule governs inline `//` comments, not a short `<summary>`.

## The reference rule

`Core` and `Infrastructure` stay host-agnostic so that a host other than ASP.NET Core can
reference them unchanged. The schema runner and the service-token CLI already do. `Core` also
owns no persistence, so EF Core and Npgsql are forbidden there too.

`src/` holds seven projects: `Api` and `EntraMailRouter`, the two hosts, over `Core` and
`Infrastructure` (N5), the mail library `Email`, the engine `Calculator` (D183) and the temporary
[`HubSpotUpload`](../shared/hubspot-upload.md), which only the API references. There is no
Application layer (N5), because for most modules that layer would be pass-through. There is no
`Shared` project either: `Core` already is the layer every host shares (D98). `Calculator` is not
a shared layer: it exists so the build fences the engine off from everything but `System.*`
(D183).

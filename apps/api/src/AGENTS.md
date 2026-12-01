# AGENTS.md — apps/api/src

Rules for every project under `src/`: the folder convention, the carve-outs, the doc-comment convention and the reference rule.

## The folder convention, and the failure each rule prevents

Why each rule holds, and the failure it prevents:
[the source layout](../../../docs/api/reference/source-layout.md).

1. **Namespace follows the folder.** IDE0130 fails the build, but not on a file with no namespace
   declaration. **Fix an IDE0130 by hand.** Plain `dotnet format` crashes on one.

2. **Folders group by concern, not by technical kind.** `Failures/`, `Results/`, `Sessions/` and
   `Interfaces/` each answer a question a reader arrives with; `Models/`, `Helpers/` and `Types/`
   answer none.

3. **An interface lives in an `Interfaces/` subfolder of the folder it belongs to**, with the
   namespace following that folder, never in one project-wide `Interfaces/` bucket, which would
   be rule 2's kind-grouping at project scale. `Core` owns the ports and `Infrastructure`
   implements them, and `Calculator` owns the interfaces its calculation steps vary by. Before
   adding an interface outside `Core` or `Calculator`, check whether it belongs in one of them.
   `git grep -n -E 'interface I[A-Z]' -- 'src/*.cs' ':!src/FinoboPlatform.Core/*' ':!src/FinoboPlatform.Calculator/*'`
   should print nothing.

4. **A port over the database is `I*Repository`, and its implementation is `*Repository`.**
   Deliberately outside the rule: `IPersonDirectory`, `IServiceTokenVerificationStore`,
   `IServiceTokenAdministrationStore`, `IOtpAttemptStore`, `IEnrichmentCache`,
   `ICalculatorRunner` (implemented by `CalculatorsService`) and the `Core/Auth` interfaces
   (`IPersonAccountLookup`, `IPersonContactLookup`, `IPersonContactMirror`,
   `IPersonProvisioner`, `IRevocationFloorReader`, `IRevocationFloorWriter`), each named for the
   role or question it answers rather than the table it reads. The list is not exhaustive.

   There is deliberately no solution-wide suffix rule for `*Service` or `*Extensions`. A service
   names module-level use-case orchestration. An extension class names the type or concern it
   extends, except DI composition, which follows rule 5. One mechanical spelling for either group
   would rename unrelated roles without preventing an architectural failure.

5. **DI composition lives in a `*Startup.cs` file**, one per feature. The extension methods inside
   **keep their call-site names**, so `AddPlatformSms` is still `AddPlatformSms` inside
   `SmsStartup`, and a class can be renamed without touching a call site.

   **In `Api`, the class is its primary extension method's name minus the verb, plus `Startup`.**
   `AddPlatformRateLimiting` gives `PlatformRateLimitingStartup`, and `UsePlatformRequestLogging`
   gives `PlatformRequestLoggingStartup`. Every `Api` startup follows this. Hold a new one to it.

   **`Infrastructure` is not held to the same spelling, and that is not drift to fix.** Its
   classes are named for the feature, and the method's `Platform` prefix only disambiguates the
   call site. These do not match their method and stay as they are:
   `AddPlatformSms`/`SmsStartup`, `AddPlatformRaadtilbolig`/`RaadtilboligStartup`,
   `AddPlatformHubSpot`/`HubSpotStartup`,
   `AddPlatformOtpAttempts`/`OtpStartup`, `AddPlatformIssueReporting`/`IssueReportingStartup`,
   `AddPlatformCronMonitoring`/`CronMonitoringStartup`,
   `AddPlatformEntra`/`EntraStartup` and `AddPlatformAnalytics`/`PostHogAnalyticsStartup`.
   The last one cannot be renamed at all: `FinoboPlatform.Api.Telemetry.PlatformAnalyticsStartup`
   also publishes an `AddPlatformAnalytics`, so the pair is `CS0104` at a call site that imports
   both namespaces.

### The carve-outs

The exceptions to these rules sit in the `AGENTS.md` beside the files they pin:
`FinoboPlatform.Api/`, `FinoboPlatform.Core/`, `FinoboPlatform.Infrastructure/Persistence/`, and
in `tests/` the IntegrationTests `Persistence/` and UnitTests `Support/Doubles/` folders.

## The doc-comment convention, and the failure each rule prevents

The comment rule in the root `AGENTS.md`, "Code principles", applies in full. This section adds what is specific to
C# XML docs.

- **Every public and internal type and member carries a doc comment, one short sentence per tag.**
  A `<summary>` that restates the member's name is correct and stays:
  `/// <summary>The API root.</summary>` on `Uri BaseAddress` is the target shape. Coverage is
  the convention, and the compiler enforces none of it (`CS1591` and `CS1573` are off). It
  prevents uneven coverage, paragraphs in one project and nothing in the next. The why-only rule governs inline `//` comments. It does not license deleting a short `<summary>`.
- **Test methods carry none.** The rule, and what it does not cover, is in
  [`tests/AGENTS.md`](../tests/AGENTS.md).
- **The tag owns the fact.** Use `<returns>` or `<exception>` only when the case is not obvious,
  such as a null or empty result or a thrown type a caller must handle. Use `<param>` only where
  the name and type do not already say it. There is no `<remarks>` and no `<para>`, and
  `<remarks>` also publishes nothing to `openapi.json`.
- **Anything longer than a sentence goes to [`docs/api/`](../../../docs/api/README.md)**, and the
  member keeps one line plus a pointer: `See <c>docs/api/modules/calculators.md</c>`.

Four traps:

- **A `<see cref="X"/>` is a use of a `using`.** `GenerateDocumentationFile` is on and IDE0005 is
  an error, so deleting a cref can orphan the using that resolved it and fail the build.
- **IDE0005 folds contiguous unnecessary usings into one diagnostic at the first line.** Fixing
  the reported line fails the build again at the same coordinates, now pointing one line down.
- **`<inheritdoc cref="X"/>` publishes, and `<inheritdoc cref="X" path="/param"/>` is silently
  dropped**, which leaves the field with no description. Never introduce one;
  [published descriptions](../../../docs/api/reference/published-descriptions.md) has the detail.
- **`CS1573` is suppressed** (`Directory.Build.props`), so a partial `<param>` set is legal.
  Document the one argument that carries information and leave the self-evident ones bare.

## The reference rule

| Project          | May reference        | Must never reference                                    |
| ---------------- | ------------------- | ------------------------------------------------------- |
| `Api`            | Core, Email, HubSpotUpload, Infrastructure | —                                |
| `EntraMailRouter`  | Core, Email, Infrastructure | `FinoboPlatform.Api`                            |
| `Calculator`     | `System.*` only     | `FinoboPlatform.*`, `Microsoft.Extensions.*`, `Microsoft.AspNetCore.*`, `Microsoft.EntityFrameworkCore.*`, `Npgsql*` |
| `Core`           | Calculator, `Microsoft.Extensions.Logging.Abstractions` | `Microsoft.AspNetCore.*`, `Microsoft.EntityFrameworkCore.*`, `Npgsql*` |
| `Email`          | Core, `Resend`, `Microsoft.Extensions.*`, Polly | Api, Infrastructure, `Microsoft.EntityFrameworkCore.*`, `Npgsql*` |
| `HubSpotUpload`  | Core, Infrastructure, `Azure.Messaging.ServiceBus` | `FinoboPlatform.Api`, `Microsoft.AspNetCore.*` |
| `Infrastructure` | Core, and Calculator through it | `Microsoft.AspNetCore.*`, Email             |
| `Tools`          | Core, Infrastructure | `Microsoft.AspNetCore.*`                               |
| `Migrator`       | Core, Infrastructure | `Microsoft.AspNetCore.*`                               |
| `UnitTests`      | Calculator, Core, Email, HubSpotUpload, Infrastructure, Tools, Migrator | —   |
| `IntegrationTests` | Api, Infrastructure, Migrator | —                                           |
| `ContractTests`  | Api, EntraMailRouter | —                                                       |


`Core` and `Infrastructure` stay host-agnostic so that a host other than ASP.NET Core can
reference them unchanged, and `Core` owns no persistence.
A breach fails the build (`FINOBO001`). Do not relax `MustNotReference` to make code compile.

There is no Application layer (N5), because for most modules it would be pass-through, and no
`Shared` project, because `Core` already is the layer every host shares (D98); add a layer only
when it earns itself. Why the seven projects are cut this way:
[the source layout](../../../docs/api/reference/source-layout.md#the-reference-rule).

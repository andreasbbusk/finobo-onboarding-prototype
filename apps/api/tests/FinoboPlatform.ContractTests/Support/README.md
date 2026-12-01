# ContractTests/Support

What a contract test stands its subject up with: the hosts it sends requests to, the
probe endpoints those hosts publish, and the doubles that let a test read what would
otherwise have left the process. A probe proves the middleware, not the product — that
a real endpoint reaches the same code is a module suite's claim to make.

**Grouped by what a fixture _is_, not by the feature it serves.** The fixture graph is a
web: `OnboardingApiHost` reaches `RecordingHubSpotUpload`, `ScriptedAddressProvider` and
`ScriptedEnrichmentCache`, and `OtpApiHost` shares `RecordingHubSpotUpload`. Under a feature
partition every one of those edges becomes a `using` from one feature folder into another —
the coupling a feature folder exists to deny. Grouping by kind never depends on how many
consumers a fixture has, so it holds still while the module suites grow.

```mermaid
flowchart TD
    suite["PlatformHostSuite — one xunit collection,<br/>because Sentry's hub is process-global"]
    suite --> hosts["Hosts/ — a host per module,<br/>plus the ones that publish probes"]
    hosts --> probes["Probes/ — the routes and shapes<br/>no real endpoint happens to have"]
    hosts --> doubles["Doubles/ — the seams, and the<br/>records of what they captured"]
```

## The groups

Folder is namespace: `Support.Hosts`, `Support.Probes`, `Support.Doubles`, and
`Support` itself. One type per file, and the file is named for the type.

| Folder     | Holds                                                                                                                |
| ---------- | -------------------------------------------------------------------------------------------------------------------- |
| `Hosts/`   | Everything a test sends a request to — `PlatformApiHost` and the per-module factories, the hand-built `PlatformTestHost`, the probe hosts, `EntraMailRouterHost` for the Entra mail router, and the parameter types they hand out |
| `Probes/`  | The routes and DTO shapes the probe hosts publish, because no real endpoint has them: one route per guard arrangement, one throw per contract code, the emitter's annotations and enums |
| `Doubles/` | The seams standing in for I/O — the identity tenant, Postgres, Raadtilbolig, inMobile, Resend, PostHog, Sentry, the console — and the records of what each one captured |
| (root)     | The files below, which belong in none of those folders                                                               |

## The files at the root

| File                   | Job                                                              |
| ---------------------- | ---------------------------------------------------------------- |
| `PlatformHostSuite.cs` | The `[CollectionDefinition]` that serializes every host-standing test |
| `RepositorySources.cs` | Locates the live TypeScript sources the cross-language checks read |
| `ErrorEnvelopeView.cs` | Reads an error body back as `{ error: { code, message, details? } }` |
| `OpenApiOperations.cs` | Reads operations out of a document as JSON, not the object model  |
| `WireNames.cs`         | The CLR-property-to-wire-key rule both contract guards read       |
| `Polling.cs`           | Repeats a read until it answers or its window closes, for the live Entra tests |
| `PlusAddressCases.cs`  | The addresses every plus-address entry point is tried with, and the refusal it must answer |
| `RefinancingCalculatorBodies.cs` | The request bodies the signed-in calculator and the onboarding calculation take |
| `RefinancingCalculatorAnswers.cs` | Reads the figures and loan counts back out of a calculator response |
| `WireLoanKinds.cs`     | The loan kinds the wire takes, read from `LoanInput`'s discriminators |
| `LoanLimitCases.cs`    | Loan lists at and over each kind's limit, and whether each is accepted |

`PlatformHostSuite` staying here is load-bearing rather than leftover: it is a collection
definition, not a host, and its namespace is the one every `[Collection(PlatformHostSuite.Name)]`
site already imports. `RepositorySources` locates repo-relative paths by walking up from
`AppContext.BaseDirectory`, so it anchors on the project's `bin/` and is indifferent to
where inside the project any source file sits.

## Worth knowing

- **Two host builders is not duplication.** `WebApplicationFactory` applies its
  configuration callbacks after `Program.cs` has read configuration and decided what to
  wire, so a factory-based test cannot vary the settings it is testing.
  `PlatformTestHost` is hand-built for that reason; `PlatformApiHost` uses the factory
  because its tests are about the endpoints the product really maps.
- **The capturing seams dodge process-global state, not I/O.** The JSON console
  formatter writes to a background-flushed `Console.Out` shared by every parallel test.
- **A double may reach a host for its default.** `ScriptedOnboardingRepository` seeds itself
  from `OnboardingApiHost`'s constants so a test that scripts nothing still gets the
  answers the host's other seams assume. That edge is why the folders are kinds.

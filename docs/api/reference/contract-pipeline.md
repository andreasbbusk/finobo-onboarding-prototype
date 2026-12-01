# The contract pipeline

How `openapi.json` is produced and gated, and how an operation is named. The short,
enforceable version (every endpoint carries an `operationId` and a tag, a spec change is a
gated diff) is in [`apps/api/src/FinoboPlatform.Api/AGENTS.md`](../../../apps/api/src/FinoboPlatform.Api/AGENTS.md). Read this before adding
an endpoint.

| Read | When |
| ---- | ---- |
| this file | producing, gating or serving the document; naming an operation |
| [Schema emission](schema-emission.md) | declaring a DTO: what a C# declaration publishes, and the attribute traps |
| [Published descriptions](published-descriptions.md) | writing a DTO's doc comments: which reach the document as a `description` |
| [Contract enforcement](contract-enforcement.md) | making architecture rule 6 hold on a new endpoint, request side and response side |

The client half (orval, the generated Zod schemas, the typed client, the emitted route
constants and the CI gates) has its rules in
[`packages/api-contracts/AGENTS.md`](../../../packages/api-contracts/AGENTS.md) and its reasoning
in [the client half](#the-client-half-packagesapi-contracts) below. It depends on
`openapi.json` only, and it needs two things from every endpoint that nothing else enforces:
**an operation's `operationId` is the name of its route constant** (`getHealth` becomes
`GET_HEALTH_ROUTE`, so an endpoint that wants `ME_ROUTE` declares `operationId: "me"`), and a
spec change is a **gated** diff, so a `dotnet build` that leaves `openapi.json` uncommitted fails
CI.

## `openapi.json` is a committed build artifact

`Microsoft.AspNetCore.OpenApi` builds the document inside the running host.
`Microsoft.Extensions.ApiDescription.Server` is the MSBuild half: it loads the built assembly,
brings the host up far enough to have an endpoint graph, and writes the result. Both are wired
in `FinoboPlatform.Api.csproj`, where `OpenApiDocumentsDirectory` points two levels up so the
file lands beside the solution, and `--file-name openapi` overrides the default name.

It is committed because that makes a contract change a reviewable diff in the PR that causes
it, and it is deterministic, or the diff would be noise: a plain rebuild, a rebuild after
`dotnet clean`, a `Release` build and a rebuild with the generation cache deleted all write the
same bytes. The emitter produces **OpenAPI 3.1.1**, whose schemas are JSON Schema 2020-12, which
is why `JsonSchema.Net` is the validator: 2020-12 is its native dialect, where NJsonSchema and
Newtonsoft.Json.Schema centre on draft-07.

**The drift gate is a byte diff, not a test.** `dotnet build` rewrites the file, so
`OpenApiDocumentTests.Committed_document_describes_the_running_application` passes by
construction once a build has run in the same tree; what it catches is an artifact that was
hand-edited or never regenerated. The gate that catches a contract change nobody committed is
`git diff --exit-code apps/api/openapi.json` after a build, in the CI job.

**That "by construction" also traps anyone mutating the document to see whether a gate bites.**
`dotnet build && dotnet test` regenerates `openapi.json` before the assertion runs, so a
deliberately stale spec repairs itself and the test passes for the wrong reason. A stale-spec
experiment has to run under **`dotnet test --no-build`** to mean anything.

## Every endpoint carries an explicit `operationId` and an explicit tag

The operation id becomes the generated client's function name and the tag the directory it
lands in, so both are public layout rather than cosmetics, and neither fails loudly on its own.

**An untagged operation is tagged with the assembly name.** Remove `.WithTags("health")` and the
operation comes back as `"tags": ["FinoboPlatform.Api"]`, so every generated module would land
in one bucket and a document-level assertion cannot see the missing tag. The guard reads the
**endpoint data source** instead:
`OpenApiDocumentTests.Every_mapped_endpoint_is_named_and_tagged` fails when any mapped endpoint
lacks `IEndpointNameMetadata` or `ITagsMetadata`.

An endpoint that is genuinely not part of the described API opts out with
`.ExcludeFromDescription()`. `MapPlatformNotFound` is the only one.

## Worth knowing

- **Prettier is not the authority over it.** `apps/api/openapi.json` is in `.prettierignore`,
  in a block of its own, because prettier would collapse single-member arrays and add a
  trailing newline and the next build would write them straight back.
- **A hand-edit does not survive an incremental build.** The generator's own target declares a
  cache file under `obj/` as its output, not `openapi.json`, so on its own it reports itself up
  to date after the artifact was edited or deleted, and a generator that has started failing is
  invisible to every warm local build while cold CI fails on it.
  `_InvalidateOpenApiCacheWhenDocumentChanged` in the csproj puts the document back in the
  incremental graph: a document newer than the cache, or missing, deletes the cache and the
  next build regenerates it.
- **The document is not served.** `MapOpenApi()` is deliberately not called: the document is a
  build output, and an endpoint serving it would have to answer the operation-id and tag guard
  above.
- **An OpenAPI-document spec belongs in `FinoboPlatform.ContractTests`.** `UnitTests` may not
  reference `FinoboPlatform.Api`, so the document is out of reach there, and every
  `IntegrationTests` test needs Docker, which a check on the wire contract must not. Which host
  serves which subject is in
  [testing per-request behaviour](cross-cutting.md#testing-per-request-behaviour).

## The client half: `packages/api-contracts`

The reasoning behind the rules in
[`packages/api-contracts/AGENTS.md`](../../../packages/api-contracts/AGENTS.md).

### The generated half

```mermaid
flowchart LR
    EP["endpoint plus DTO<br/>FinoboPlatform.Api"]
    SPEC["apps/api/openapi.json<br/>committed build artifact"]
    ORVAL["orval"]
    EMIT["scripts/emit-route-constants.ts<br/>scripts/emit-loan-limits.ts"]
    Z["generated/contracts.zod.ts<br/>generated/contracts.ts"]
    R["generated/routes.ts<br/>generated/loan-limits.ts"]
    OV["overlays/<br/>hand-written, never regenerated"]

    EP -- "dotnet build" --> SPEC
    SPEC --> ORVAL --> Z
    SPEC --> EMIT --> R
    Z --> OV
```

`pnpm --filter @finobo/api-contracts generate` runs orval, then the constant emitters, then
prettier over both output trees — prettier last, so the format gate and the drift gate agree on
the bytes instead of fighting over them the way they would over `apps/api/openapi.json`.

**Orval, not kubb.** When the generator was chosen, kubb 5 dropped every numeric
`minimum`/`maximum` — the money, interest-rate and term caps among them — and nothing on
the spec side could bring them back. It also read nullable strings as `z.null()` and had
no stable client plugin. The lost bounds decided it: the loss is silent, and it sits in
the money path.

**The lockfile pins the orval version in use, not any prose.** `package.json`
declares `^8.24.0`, which permits every later 8.x, so a version named in a document would
go stale without anything failing.

**Optionality and nullability come from the .NET DTO.** `UpdatePersonRequest` generates as
`first_name: zod.string().min(1).max(…).optional()` and
`address: zod.string().max(…).nullish()` — optional-and-not-nullable versus
optional-and-nullable — only because `apps/api` declares the first non-nullable and the
second nullable, and declares neither with the C# `required` modifier. The response
schemas keep every key required for the mirror-image reason.
[Schema emission](schema-emission.md) has the matrix. **That does not generalise to every
rule.** Where the rule is one JSON Schema cannot express — a `.trim()` on the person and
phone fields is the example — no generated schema carries it whatever the DTO declares, and
the .NET side is the authority: `UpdatePersonRequest` trims in the setter before validating.

**Zod schemas, not types only.** Types-only generation would silently delete
validation from a fintech funnel. The numeric bounds, `.email`, `.regex` and length
rules are what `apps/web`'s form and server-function parse sites check, and `apps/web`
parses the session-bearing responses (registration, password change and reset, email
change, refresh) through `generated/zod`. None of that survives a types-only run.
`apiFetch` itself does `return json as T`.

### Route constants (decision N11)

Orval emits URL builder functions, not constants, so `scripts/emit-route-constants.ts`
derives `generated/routes.ts` from `openapi.json`. The emitted module has **no
imports**, so importing a constant never pulls the API client in behind it, and
`/person/consents/{type}` is rewritten to `/person/consents/:type`, the shape a client
builds URLs with. No `apps/web` code imports a route constant from either set yet —
`configure-transport.ts` matches its public paths as string prefixes.

### Loan limits

JSON Schema has no keyword for a per-category count, so the API publishes
`LoanFieldRules`' table as the vendor extension `x-max-loans-per-category` on every request's
`loans`, and `scripts/emit-loan-limits.ts` writes it to `MAX_LOANS_PER_CATEGORY` in
`generated/loan-limits.ts`, keyed by the category's wire value. Orval ignores the extension, so no
generated schema enforces it. The emitter refuses a document with no table or with two that
differ.

### How the breaking-change gate picks its base

The breaking-change gate checks out `github.event.pull_request.base.sha` — the
commit the merge ref was built on — not `github.base_ref`. In a native stack
GitHub sets `base_ref` to the stack trunk for branch protection, but `base.sha`
still points at the layer directly below; comparing against the trunk would
re-run every break from lower layers on every PR above. Standalone pull requests
behave the same: `base.sha` is the base branch tip the merge ref used.

The gate compares against an **empty document** when that base has no
`apps/api/openapi.json` — which is true of the branch that introduces it, and of
any base predating it. That direction is the harmless one: findings are only
raised for operations present in the base, so an empty base reads as "everything
is new", never as "everything was removed".

# HubSpot transport

One hand-written HTTP client for every call the API makes to HubSpot. The lead upload and
onboarding's bank list go through it, so timeouts, retries, error handling and the portal check exist
once. HubSpot ships no .NET SDK, so this is a typed `HttpClient` in `Infrastructure/HubSpot/`, shaped
like the RådtilBolig client.

A call with no token never reaches the guard: the branch is taken once, at wiring time. `PlatformHubSpotStartup` (called from `Program.cs`)
binds the `HubSpot` section, sets `LogWhenUnconfigured` from the host environment, and hands the
options to `AddPlatformHubSpot`. It returns whether it registered the transport that reaches
HubSpot, which the upload reads to decide whether to start. A second registration is a no-op
that returns false: a second pipeline would nest one guard inside another, and the inner one waits
on the outer's gate until the deadline.

## Configuration

| Setting | Meaning |
| ------- | ------- |
| `HubSpot--AccessToken` | Vault secret, bound as `HubSpot:AccessToken`. Its scopes are listed in `bicep/README.md`, including `oauth`, which the portal check needs |
| `HubSpot:PortalId` | The portal the token must belong to |
| `HubSpot:CalculatorEventName` | Per-portal calculator event. The event is skipped while its name is unset |
| `HubSpot:AttemptTimeout`, `TotalTimeout`, `MaxRetryAttempts`, `RetryDelay` | 5 s, 15 s, 1, 1 s |
| `HubSpot:MaxResponseBytes` | 1 MB, the most of any response body downloaded |
| `HubSpot:BaseAddress` | `https://api.hubapi.com/`. The startup check requires https |

`bicep/api.bicep` sets the portal. Local, dev, previews and staging all point at the sandbox
`149544227`, so beta leads never reach sales. Prod points at `144844872`. The guard still refuses
every call until the vault token belongs to that portal.

With no token, a stand-in replaces the socket handler, so nothing reaches the network. Development
and Test use `LoggingHubSpotHandler`, which logs the method and operation name. Every other
environment uses `NullHubSpotHandler`, which logs nothing. Either way the call fails as
`NotConfigured`, so no caller mistakes it for an answer. Startup never throws on a missing secret,
because `dotnet build` boots the host without secrets.

## The portal guard

Before the first call, `HubSpotPortalGuard` reads `account-info/2026-03/details` and compares its
`portalId` with `HubSpot:PortalId`. It fails closed: a mismatch, a non-2xx (a 403 where the key
lacks `oauth`), a body with no `portalId`, or an unset `HubSpot:PortalId` refuses the call without
sending it. That keeps a key minted for production from writing there from an environment
configured for the sandbox. Only a confirmed answer is cached for the process. A failed check is
not, so the next call retries it. The configured id is trimmed before the comparison.

Neither the token nor the confirmed portal is ever refreshed: both are read once per process, so a
rotated key takes effect on the next revision or restart. That is accepted, since a rotation is rare
and a restart is cheap.

## Retry and timeouts

- Only a call that changes nothing is retried: a `GET`, or a `POST` with `IsReadOnly` set, as search and batch
  read are. The flag is ignored on any other method.
- One retry, exponential backoff with jitter, on a transient failure. A **429 is not retried**.
  HubSpot documents no `Retry-After` and limits per ten-second window, so the caller decides when to try
  again.
- A retryable attempt waits 5 s. A call that is never retried gets the whole 15 s, which is also
  `HttpClient.Timeout` and so covers the portal check and reading the body.
- A call can set a shorter deadline of its own, `HubSpotRequest.Timeout`, over its retry, the portal
  check and the body. It runs on the registered `TimeProvider` and fails as `Timeout`. The bank list's
  read uses a fixed 3 s.

## Errors

`HubSpotException` is the only exception that leaves the transport. It carries `Kind`
(`NotConfigured`, `Timeout`, `Network`, `Http`, `InvalidBody`, `PortalMismatch`, `PortalUnverified`),
the `Status` where HubSpot answered, and HubSpot's error `Category`, kept only if it matches
`UPPER_SNAKE`. The message is never read. At most 64 KB of an error body is read for the category,
and a longer one has none.
`HubSpot:MaxResponseBytes` (1 MB) caps what `HttpClient` downloads at all; a larger body fails
as `InvalidBody`. The portal check's account-info read sits inside the handler chain, where that
cap does not reach, so it goes through the same 64 KB read as an error body and refuses a longer
answer as `InvalidBody`. It never carries the response body or anything the call was about. A caller's own
cancellation propagates as itself.

## PII

A HubSpot path carries a contact's id, which no scrubber rule recognises, so this client keeps its URLs
out of logs and breadcrumbs ([the PII scrubber](telemetry/sentry/pii-scrubber.md#query-values)). A request with an
id in its path sets `PathTemplate`, such as `crm/v3/objects/contacts/{id}`, which its span shows instead
([outgoing calls](telemetry/sentry/traces.md#outgoing-calls)). Our
own lines name the operation (`contacts.search`), never the path. The transport also refuses a path that
resolves off the API root, so the bearer token cannot leave HubSpot's host.

## Calls

| Operation | Caller | Path | Scope |
| --- | --- | --- | --- |
| `properties.get` | [`onboarding`](../modules/onboarding.md#the-bank-list) | `crm/properties/2026-03/contacts/beregner_voksen_1_nuvaerende_bank` | `crm.objects.contacts.read`, one of the many HubSpot's 2026-03 spec accepts |
| `contacts.search` | [upload](hubspot-upload.md#receiving) | `crm/v3/objects/contacts/search` | `crm.objects.contacts.read` |
| `contacts.create` | [upload](hubspot-upload.md#receiving) | `crm/v3/objects/contacts` | `crm.objects.contacts.write` |
| `contacts.update` | [upload](hubspot-upload.md#receiving) | `crm/v3/objects/contacts/{id}` | `crm.objects.contacts.write` |
| `meetings.upsert` | [upload](hubspot-upload.md#receiving) | `crm/v3/objects/meetings/batch/upsert` | `crm.objects.contacts.write` |
| `meetings.associate` | [upload](hubspot-upload.md#receiving) | `crm/v4/objects/meetings/{id}/associations/default/contacts/{id}` | `crm.objects.contacts.write` |
| `owners.lookup` | [the consultant sync](../modules/meetings.md#the-consultant-table) | `crm/v3/owners/?email={mail}&limit=1` | `crm.objects.owners.read` |

HubSpot's spec names `crm.objects.contacts.write` for the two meeting calls. Whether the API's own key carries
everything they need is unverified until a booking on a preview writes to the sandbox. A missing scope answers
`403`, which the upload treats as transient on a write: it retries for about 31 minutes, holding the contact's
later writes, then dead-letters the write. A `403` on `owners.lookup` raises the consultant sync's issue, and
the next day's run asks again ([the consultant table](../modules/meetings.md#the-consultant-table)).

## Adding a call

Add one file, or one folder, per call group in `Infrastructure/HubSpot/`. The upload's own calls live in
`FinoboPlatform.HubSpotUpload` instead, so they are deleted with it. It describes each call as a
`HubSpotRequest` (identifier-free operation name, method, already-escaped path and body) and calls
`HubSpotTransport.SendAsync<T>` or `SendAsync`. Register it with one DI line. Do not call
`AddPlatformHubSpot` again.

# person

The signed-in customer's own profile and their marketing consents — plus a
household-member patch and that member's current income and history. Profile and consents
are the only routes whose reads go through the caller's own database role
rather than the backend's.

```mermaid
flowchart TD
    Req(("Request to /person or<br/>/person/consents")) --> Guards["Authorization: the<br/>Authenticated policy"]
    Guards -- "no token" --> U401["401 unauthorized"]
    Guards --> Bind["Model binding, then DataAnnotations<br/>plus the at-least-one-key rule"]
    Bind -- "fails" --> B400["400 bad_request<br/>Request validation failed"]
    Bind --> Svc["PersonService, on the caller's auth user id"]
    Svc --> Scope["PersonRepository opens<br/>PlatformScopeFactory.ForUserAsync"]
    Scope --> Row["person and consent, under the<br/>select-own policies"]
    Scope --> Rpc["append_consent_event,<br/>which reads auth.uid()"]
    Row -- "no person row" --> Miss["404 not_found"]
    Rpc -- "P0002, no person row" --> Miss
    Scope -- "42501 from the column grant" --> G403["403 forbidden"]
    Row -- "42501, dropped SELECT grant" --> E500["500 internal_error"]
    Row --> Ok(("200"))
    Rpc --> Ok
```

## The endpoints

| | Answers |
| --- | --- |
| `GET /person` | the seven profile keys, and deliberately not `id` |
| `PATCH /person` | the stored row **with** `id`, after a partial update |
| `GET /person/consents` | one entry per consent type, undecided ones as `granted: false` |
| `PUT /person/consents/{type}` | the decision just recorded |
| `PATCH /person/{id}` | a household member's identity / employment / current income; returns the household |
| `GET /person/{id}/economy` | that member's current income pair |
| `GET /person/{id}/economy/history` | that member's recorded income figures, oldest first |

The `id` asymmetry between the two person responses is the contract as written in
the .NET response records, not an API decision.

## Why the scope matters here

Every other module runs as `service_role`. This one runs as `authenticated`, and
two things depend on it in ways nothing else would notice.

- **`append_consent_event` reads `auth.uid()`** and raises `28000` when there is
  none, so the write simply fails in a backend scope. It is the only RPC in the
  repository that must run as the person.
- **The column-level grant** lets `authenticated` update `first_name`,
  `last_name`, `address`, `zip_code` and `city`, and withholds `email`, `phone`,
  `auth_user_id`, `id` and the timestamps. A statement that reaches for one of
  those is `42501`, and `PersonRepository` answers it as **403** rather than letting
  it become the opaque 500 an unclassified `PostgresException` would: a caller
  reaching for a column they may not write has made the mistake, so it is a 4xx, and
  it must not page. The phone is written only by the Auth module's phone change
  ([`auth.md`](auth.md#the-phone-change)), and `PATCH /person` cannot write it.

Reads are the invisible half: nothing sets `force row level security`, so a read
in the wrong scope returns the same rows and looks correct.
`PersonRepositoryTests` counts every visible `platform.person` row through the
module's own unit of work — one under the caller's scope, more than one under the
backend's — because a read filtered by the caller's own id proves nothing.

**Only the write path translates `42501`, and the narrowness is the point.** On a
SELECT, RLS *filters rows*; it does not refuse the statement. So a `42501` on a read
cannot be an authorization outcome at all — it can only be a grant that was dropped or
never applied, which is an operator defect. Answered as 403 it would tell the caller
they may not read their own profile, and a 4xx never reaches Sentry, so a broken
deployment would look like a permissions decision and never page. Reads therefore go
through `DbFailure` as an `InternalErrorException` — the opaque 500 that does page,
with the SQLSTATE on the log line and Postgres's `Detail` (the row values) never
read. Widening the write catch is the mistake the shape exists to prevent.

**Each method is its own unit of work.** Every one opens its own scope and completes it,
so a caller that already holds a scope cannot call these — a second transaction on the
same context is refused. And a refusal is always caught *outside* the scope: a raised
exception aborts its transaction, so the scope has to be disposed, and therefore rolled
back, before anything decides what the failure means. Catching inside would leave
`CompleteAsync` to commit a transaction Postgres has already given up on. That applies
to the column grant's `42501` and to `append_consent_event`'s `P0002` alike.

The consent list is two statements in one scope — the person id, then the consent view
filtered by it. That view is `security_invoker` over `consent_event`, so the policy is
what restricts the rows and the `where` clause is defence in depth.

## The patch is tri-state, and every part of that is load-bearing

`PATCH /person` has to tell three cases apart: a key the caller did not send, a key
sent as null, and a key sent with a value. Absent leaves the column alone, null clears
it. A nullable field cannot carry that on its own, so presence is *observed* rather
than inferred — System.Text.Json calls a setter only for a property the payload
actually names, so each setter records that the request named its field, and
`PatchValue<T>` carries the pair on to the domain. `default` is the absent case, so a
field nobody set is absent without anyone having to say so, and `ApplyTo` keeps the
absent-versus-provided branch in one place rather than at five call sites.

Two consequences a reader of the DTO would otherwise trip over.

- **The setters also trim, and the order matters.** The contract's field schemas are
  `z.string().trim()`, and Zod trims *before* it applies the length bounds. Trimming
  after validation would let three spaces satisfy `min(1)` and then store an empty
  string.
- **`Validate` carries two arms that HTTP can no longer reach.** With
  `RespectNullableAnnotations` on, System.Text.Json refuses an explicit null for a
  non-nullable property before anything binds, so only the at-least-one-field rule
  still fires through a request. The null arms are kept rather than deleted because
  dropping them changes the DTO's shape for any non-HTTP caller, which is a decision of
  its own.

`PersonPatch` is exactly the five columns `authenticated` holds an update grant on. A
sixth field would be refused by Postgres with `42501` rather than written, which is why
the shape is not wider — the grant is the specification.

## The consent list is a complete state set

Consent is an append-only event log, so a type the caller has never decided has no row
at all. `GET /person/consents` answers one entry per known type in a fixed order
regardless, undecided ones as `granted: false`, so a client never has to know that
absence means anything. The three wire spellings are the
`consent_event_consent_type_chk` values as much as they are the contract's — one set of
literals with three readers — and the `ConsentType` enum in `openapi.json` carries
them to the client.

Parsing a stored type is deliberately tolerant where reading and strict where routing.
A row whose type this build does not know is reported undecided rather than taking the
whole consent list down with it: a value that reached the table outside the check
constraint must not make a read fatal. The route parameter goes through the strict
parse instead, because `[AllowedValues]` has already narrowed it — an unknown value
there is a wiring mistake, not a client one.

## One missing row, one status

The profile and consent endpoints answer a caller with **no person row** with `404 not_found` and a message
naming that endpoint's verb. It is the same condition every time — the repository answers null,
and `PersonService` is the only place that decides what null means — so answering it two
different ways could only be an accident.

It was one until PLAT-383. `GET /person/consents` answered `500 Failed to fetch consents` and
`PATCH /person` answered `500 Failed to update person`, while `GET /person` and
`PUT /person/consents/{type}` answered 404 for the identical missing row — and the two that
disagreed documented the condition in the same words, "the caller has no person row". The reason
on record was PostgREST's `.single()` in the backend this one replaced, which reports a missing
row as an *error* and left the `notFound` branch written beside it unreachable. That stopped
being the mechanism the moment `IPersonRepository` started returning null for it, so the 500s
were carrying a dead constraint.

The status was also the wrong channel. A 500 tells the customer nothing they can act on, and it
pages on-call for a caller who has simply not finished signup — where a 404 is a client error
that stays out of Sentry and reads as an instruction.

## Two things a later module inherits

The request and response shapes are declared the way the OpenAPI emitter needs
rather than the way C# would suggest: **responses are positional records**, whose
constructor parameters are all published as required, and **request bodies are
classes**, whose properties are optional unless they carry the C# `required`
modifier. And the consent path parameter is a `string` narrowed with
`[AllowedValues]` rather than an enum, because enum route binding matches member
names and would accept `MarketingInformation` while refusing
`marketing_information`. Both are measured in [schema emission](../reference/schema-emission.md).

One trap belongs with the request half rather than with the emitter. `UpdateConsentRequest.granted`
carries the C# `required` modifier and **not** `[Required]`, because `[Required]` fails
only on null: on a `bool` it enforces nothing at all, so `{}` would bind as
`granted: false` and answer 200 to a body that named no decision. The modifier is what
publishes the key as required *and* makes an absent one a 400.

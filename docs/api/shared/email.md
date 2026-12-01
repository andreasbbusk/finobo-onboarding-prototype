# Email

Finobo mails two kinds of code. The API mails the email-change codes, which prove a customer
holds the current address, then the new one (D189). Entra offers no ownership proof for a
changed address: a Graph identity write takes effect at once, and there is no
verify-an-address call outside sign-up, so the proof is ours to build (D146). The Entra mail
router mails Entra's one-time codes for sign-up and password reset, which Microsoft used to
mail itself (D185). The API also mails the household invite
([invite send](../modules/household.md#invite-send)). The diagram below is the email change; the router has
[its own section](#the-entra-mail-router). A signed-in phone change texts its code instead of
mailing it and shares the six-digit code, `ContactChangePolicy`, `PendingContactChange`,
`ContactChangeFlows` and the charge, compare and refund steps (`ContactChangeRedemption`) with
the email change (D190). It has one stage, and its flow is a `phone_change` row. See
[`auth.md`](../modules/auth.md#the-phone-change).

```mermaid
sequenceDiagram
    autonumber
    participant W as apps/web
    participant A as apps/api
    participant D as Postgres
    participant R as Resend
    participant G as Microsoft Graph
    W->>A: PATCH /auth/email (new address, refused if unchanged)
    A->>D: replace the open change, at either stage, with an email_change_current row
    A->>R: POST emails (six digits, to the current address, the new one masked)
    A-->>W: 202 flowId, into an httpOnly cookie
    W->>A: POST /auth/email/confirm-current (flowId, code)
    A->>D: charge one attempt on the caller's own email_change_current row
    A->>A: compare digests, and a match refunds the charge
    A->>D: move the row to email_change with a new digest, a fresh expiry and no attempts
    A->>R: POST emails (six digits, to the new address)
    A-->>W: 202
    W->>A: POST /auth/email/confirm (flowId, code)
    A->>D: charge one attempt on the caller's own email_change row
    A->>A: compare digests, and a match refunds the charge
    A->>G: PATCH users/{oid} identities
    A->>D: mirror onto platform.person, then delete every open email change of the person
    A-->>W: 204
```

The flow's stage is the row's `kind`: `email_change_current` until the current address is
proved, then `email_change`. A charge names its stage, so a first code can never be redeemed at
the step that writes the directory. Step 8 is one conditional update on the kind, so two correct
first codes in flight move the row once and mail one second code, and the other answers like a
wrong code. Each row is written before its mail is sent, so a refused send leaves an expiring
flow and a 502, and the customer starts again.

Each code is six digits from `RandomNumberGenerator`, valid for **15 minutes**, with **five**
wrong guesses per stage; `ContactChangePolicy` and `ContactChangeCode` hold the numbers. The
row stores an **unkeyed SHA-256 of `{flowId}:{code}`**. Six digits is a space no work factor
makes unsearchable, so what stops a guess is the attempt cap, the per-account limit and the caller's
own session. The digest keeps a code out of a backup, and the flow id keeps one precomputed
table from covering every row. The routes and their refusals are in
[`auth.md`](../modules/auth.md#the-email-change).

The first mail, `email-change-current-code.html`, may reach someone the customer no longer
trusts, so it shows the new address only as its first character and its domain
(`MaskedEmail`: `r***@finobo.dk`). It tells the reader never to share the code, and to write to
`account@finobo.dk` if they did not ask. It carries no link. The second mail,
`email-change-code.html`, goes to the new address.

## Configuration

| Key | Source | What it is |
| --- | ------ | ---------- |
| `Resend:ApiKey` | the vault, as `Resend--ApiKey` | the SDK's bearer token |
| `Resend:Timeout` | `Resend__Timeout`, which no deployment sets; it defaults to 8 s in the API (`Timeouts.ResendEmailSend`) and to 1.5 s in the router (`Timeouts.EntraMailRouterResendSend`) | the deadline of one send |
| `Resend:Senders:Account` | `Resend__Senders__Account`, from `mailSenders` in `bicep/modules/shared-app-settings.bicep` (D115) | the From address of account mail: `account@beta.finobo.dk` on dev and staging, `account@finobo.dk` on prod |

Every `EmailMessage` names its kind of mail, an `EmailKind`, and the client sends it from that
kind's address, so a recipient can reply. `Core` names only the kind; the address is the host's
configuration. The two email-change codes, the household invite and the Entra mail router's
one-time code are all `Account` mail.

Without the key, `AddPlatformEmail` registers a stand-in: the **logging** one in Development and
Test, and the **fail-closed** one everywhere else, Staging included, which reports
`email_provider_not_configured` so the email change answers 502. The logging stand-in writes the
subject and the body and no form of the recipient, because the body carries the code. With the
key, every kind needs an address: a host that lacks one refuses to start with an
`OptionsValidationException` naming the missing key. The Entra mail router has no stand-in, so it
refuses to start without the key as well.

The client is the official `Resend` SDK, in a library of its own, `FinoboPlatform.Email`, with
its options, the two stand-ins and `AddPlatformEmail`. It is not in `Infrastructure`, because
the SDK depends on `Microsoft.AspNetCore.WebUtilities`, which `FINOBO001` forbids there. A host
that sends mail references the library and sends in-process. Both hosts bind the `Resend`
section with `ResendOptions.From`, the router with its own shorter default timeout, and pass the
options to `AddPlatformEmail`. The API's
`AuthModuleStartup` sets `LogWhenUnconfigured` from `PlatformEnvironments.LogsInsteadOfSending`,
the rule the SMS client follows too; the library cannot reference the API, so the decision stays
there. The router requires the options complete first, so it never gets a stand-in.
`Core` keeps what the flows use: the `IEmailClient` port, `EmailMessage`, `EmailDelivery` with
its reasons, and the templates. The port never throws for a delivery failure: it returns an
`EmailDelivery` with a reason (`resend_timeout`, `resend_request_failed`, `resend_http_error`),
logged without the recipient or the body. Each mail presents its own idempotency key: the email change
uses `email-change-current/{flowId}` and then `email-change/{flowId}`, the household invite
`household-invite/{inviteId}`, and the router `entra-otp/{correlationId}/{SHA-256 hex of the code}`.
A failed invite mail answers 500.

## The Entra mail router

Entra's custom email provider posts the address and the one-time code to
`FinoboPlatform.EntraMailRouter`, a second host in the solution and its own container app,
`ca-{env}-platform-mail`. It mails the code through Resend and tells Entra to continue. There is no
fallback: if the router fails, Entra sends no code (D185). What the API's `challenge` call gets back
then has not been measured yet. It runs as exactly one replica and as its own identity,
`id-{env}-platform-mail`, which reads `Resend--ApiKey` and no other secret (D196). The tenant side is in
[`entra-tenant-setup.md`](../../setup/entra-tenant-setup.md#9-the-custom-email-provider), and the
payload in [the callout](../reference/entra-otp-send-callout.md).

```mermaid
sequenceDiagram
    autonumber
    participant E as Entra
    participant M as Entra mail router
    participant R as Resend
    participant S as Sentry
    E->>M: POST /otp-send, bearer token
    M-->>E: 401 for a missing or invalid token
    M-->>E: 403 for another app's token or another tenant's event
    M-->>E: 400 without address, code or correlation id
    M-->>E: 503 when the address is over its cap
    M->>R: POST emails, from the Account address
    R-->>M: not delivered
    M->>S: issue "A one-time code was not mailed"
    M-->>E: 502
    R-->>M: delivered
    M-->>E: 200 continueWithDefaultBehavior
```

The refusals and the send are alternatives, checked top to bottom. The bearer check takes the issuer
from the tenant's metadata and accepts an audience of the router's client id or its App ID URI; a
token that fails it gets 401. The authorization policy then requires that `azp` (v2) or `appid` (v1)
is Microsoft's Authentication Events service, `99045fe1-7639-4a75-9d4a-577b6ca3810f`, because other
apps in the tenant can get a token for the same audience; a valid token from another app gets 403.
The tenant check compares the payload's `tenantId` with the configured one. A send takes its place
in the cap before Resend is called, so concurrent callouts for one address cannot pass the cap
together; a delivered mail keeps the place for the window and a failed one gives it back. The
Sentry issue carries the tag `service: entra-mail-router`, the router's reason and Resend's status.

The router sends one template, `one-time-code.html`: Danish, with the code and nothing else
to fill in, for sign-up and reset alike. Nothing in the payload tells the two apart, and the
locale says nothing about the customer (D186). It is sent as `Account` mail, so a reply
reaches a real mailbox.

The router has no stand-in in any environment: it passes `ResendOptions` through
`ThrowUnlessConfigured`, so it refuses to start without `Resend__ApiKey` or a sender
address. The key arrives from the vault through a Container Apps secret, and the addresses from
Bicep.

## Adding a kind of mail

A new kind of mail, support or marketing for example, takes three steps:

1. Add a member to `EmailKind` in `src/FinoboPlatform.Core/Email/`.
2. Give it an address in every environment in `mailSenders` in
   `bicep/modules/shared-app-settings.bicep`. The type requires one per environment, and both
   templates set every kind there as `Resend__Senders__<Kind>`.
3. Pass it as the `Kind` of the mail's `EmailMessage`.

Resend verifies the domain, not the mailbox, so the mailbox behind the address has to exist for a
reply to reach anyone. A host with the key but no address for the new kind refuses to start,
naming the key, and that includes a local run whose `appsettings.Development.json` sets the key.

## Templates

Mail copy lives in `src/FinoboPlatform.Core/Email/Templates/*.html`, never in a C# string. The
csproj embeds the files and `EmailTemplate` reads them. Rendering is pure, an in-assembly
resource plus `WebUtility.HtmlEncode`, so it sits in `Core` and needs no port.

- The file opens with `<title>…</title>`, which is the **subject** and is not sent. The rest,
  trimmed, is the HTML body, so the subject stays beside the copy it belongs to.
- Placeholders are `{{name}}` (a letter, then letters or digits), in the subject or the body.
  Every value is HTML-encoded, so a name or a URL cannot inject markup.
- A render must supply **exactly** the template's placeholders. A missing template, a
  malformed placeholder, an unfilled one or an unknown value throws `InvalidOperationException`
  on first use, which is a programming error and an opaque 500.

To add a mail, drop `your-mail.html` into that folder and call
`EmailTemplate.Load("your-mail").Render(values)`, putting the result's `Subject` and `Html` on
an `EmailMessage`. `EmailTemplateTests` renders every embedded template with hostile values,
so a new file is covered without a new test.

## Worth knowing

- **Neither `202` asks the directory**, so both answer the same whether or not the new
  address is registered; "already in use" surfaces only at the last confirm.
- **A restart draws a fresh code with a fresh five-attempt cap.** `PATCH /auth/email` is rate
  limited per signed-in account (`updateEmail`, [rate limiting](rate-limiting.md#the-policies)), so a
  session holder mails the current address that many times a window, from however many IPs (René,
  2026-10-22, PLAT-612).
- **A customer who has lost the old mailbox can no longer change their email themselves.**
  The first code goes only to the address the account holds, and no step skips it.
- **The write does not close the old address.** The old address keeps signing in for minutes
  while the directory converges, so confirming does not protect a customer who moves off an
  address someone else can read.
- **`platform.auth_flow` is shared with the tenant's own flows.** A tenant-code row holds a
  continuation token and no digest; an `email_change_current` or `email_change` row holds a
  digest and no token. `auth_flow_kind_credential_chk` rejects either without a digest. Every
  repository read filters on the kind as well as the id, or a flow id opened for one kind could
  be redeemed at another kind's confirm.
- **Local mail has one path, and this port is it.** There is no local relay and no mail
  catcher. `appsettings.Development.example.json` carries `Resend:ApiKey` empty, and left
  empty the email change logs both codes instead of sending them, which is how the flow is
  walked locally.
- **The router never logs the address or the code.** Its callout line carries the request
  type, locale, market, correlation id and the ids of the listener, extension and client app,
  because Log Analytics keeps the line unredacted.
- **The router's cap is in memory** (D187): five codes to one address in 15 minutes, delivered
  or in flight, keyed by a hash of the trimmed, lower-cased address, so the process holds no
  address. A second replica would have its own count, which is why there is one.
- **A send Entra gave up on still completes.** Entra waits at most 2 s and retries at most once. The
  router sends with `CancellationToken.None` and the router's shorter `Resend:Timeout`
  (see Configuration), which lands inside that window.

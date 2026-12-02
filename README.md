# Finobo onboarding prototype

An isolated copy of the onboarding from Finobo's customer platform: the web app, the backend it
calls and the database behind it, and nothing else.

This is not the platform repository. It was cut down to what the onboarding needs in order to run
and to show the changes described below. It holds no history from the platform, no credentials, no
customer data and no connection to an external service.

## What is in the copy

| In | Left out |
| --- | --- |
| The onboarding screens, from the first question to the result and the booking | Login, sign-up and account creation |
| The backend modules the screens call: address, OTP, onboarding, meetings and the calculator | The signed-in shell and everything behind it, such as the dashboard |
| The Postgres schema and the seed data the modules read | Every other module and screen of the platform |
| The shared packages the screens use: components, design tokens, translations, API contracts | Real SMS, address, CRM and mail services (see [Stand-ins](#stand-ins-for-external-services)) |

## Changes that are not in the platform yet

Three pull requests against the platform's `staging` branch, applied here as one commit each:

- **#1169** gives icon buttons, choice chips and loan rows a press state, and defines the easing
  curves and the press scale once instead of in each component.
- **#1170** shortens the step change from about 500 ms to 220 ms and makes it directional: back
  moves the page the other way.
- **#1171** shows the result page's booking button after about 1.1 s instead of 1.6 s, and keeps
  the amount from jittering while it counts up.

The sidebar part of #1169 is left out, because the copy has no sidebar.

## How the parts fit together

```mermaid
flowchart LR
    Browser -- "httpOnly proof cookies<br/>after the OTP" --> Web["apps/web<br/>server functions and loaders"]
    Web -- "generated client<br/>proof cookies forwarded" --> API["apps/api<br/>.NET 10"]
    API -- "inside a PlatformScope" --> DB[("Postgres<br/>RLS")]
```

The browser never reaches the API or the database. The web app's server functions call a client
generated from the API's OpenAPI document, and forward the cookie that proves the phone number.
Only the API talks to Postgres, and it runs every call inside a `PlatformScope`, which makes
row-level security apply.

The one guard on the flow is that cookie. `POST /otp/verify` sets it, and `/onboarding/calculate`,
`/onboarding/economic-check` and `/meetings/book` refuse a request without it.

## Where things are

```
apps/
  web/    TanStack Start app; the onboarding is in src/features/onboarding
  api/    .NET 10 solution: the backend and the only database consumer
packages/
  api-contracts/   the client and Zod schemas generated from apps/api/openapi.json
  ui/              shared components (Base UI, CVA, Tailwind)
  tokens/          design tokens, including the easing curves
  i18n/            Paraglide catalog, Danish and English
  brand/           logos, fonts and brand constants
  pii-redaction/   the rules that scrub personal data from error reports
  config-*/        shared ESLint and TypeScript configuration
docs/api/          the backend: host, modules, request pipeline, data layer
```

Inside `src/features/onboarding`:

| Path | Holds |
| --- | --- |
| `lib/steps.ts` | `ONBOARDING_STEPS`, the ordered list the flow reads |
| `components/steps/` | one folder per step, each unaware of the others |
| `components/shell/` | logo, progress, advisor message and navigation around a step |
| `onboarding.store.ts` | the answers, kept in the browser tab |
| `onboarding.functions.ts` | the server functions that call the API |
| `lib/` | the rules, such as when a loan counts as filled in |

## The backend

The API serves twelve operations in five modules. Each module has a page in
[`docs/api/modules/`](docs/api/modules/).

| Module | Operations |
| --- | --- |
| Address | `GET /address/search`, `POST /address/enrich` |
| Otp | `POST /otp/send`, `POST /otp/verify` |
| Onboarding | `POST /onboarding/lead`, `GET /onboarding/banks`, `POST /onboarding/fixed-expenses-estimate`, `POST /onboarding/calculate`, `POST /onboarding/economic-check` |
| Meetings | `GET /meetings/slots`, `POST /meetings/book` |
| Host | `GET /health` |

The contract starts in C#. Building the API writes `apps/api/openapi.json`, and the web app's
client and schemas are generated from it. A change to an endpoint therefore touches the module,
`openapi.json`, the regenerated contracts and the web code that calls it together. See the
[contract pipeline](docs/api/reference/contract-pipeline.md).

## Stand-ins for external services

Two settings let the copy run without anything outside it:

- **`Otp:FixedCode`** is a four-digit code that every OTP uses. No SMS is sent: the only SMS client
  writes the message to the log.
- **`Raadtilbolig:Seeded=true`** answers the address provider from `homes.json`, a list of invented
  addresses. The real mapper, cache and bank suggestion run on those answers. **Testvej 12** is a
  seeded address in Aarhus with registered loans.

HubSpot is not configured. The bank list is served from the rows seeded into `platform.bank`, and
the meetings stub books one of two seeded consultants without sending an invitation.

Setup, ports and every setting are in
[`docs/setup/local-configuration.md`](docs/setup/local-configuration.md).

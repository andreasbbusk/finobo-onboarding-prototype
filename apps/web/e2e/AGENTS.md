# AGENTS.md — apps/web/e2e (Playwright journeys)

A journey is a customer's path through a feature in a real browser, against the real web build,
the real .NET API and a fresh Postgres. This file holds every e2e rule and how to run, debug and
add journeys. The Testing section of [`apps/web/AGENTS.md`](../AGENTS.md#testing) says what
journeys cover next to Vitest.

## Rules

The stack:

- A journey boots the real stack through `stack/` and never mocks a server function or an API
  call.
- Two providers are faked, inMobile (SMS) and Raadtilbolig (address lookup), by one server in
  `fakes/`. A new call to either gets a fake route, not a mock in the spec. The fake answers 501 to
  a call it does not know, and that rule covers only providers whose base address points at it.
- A fake's failure is keyed by its input (a Raadtilbolig home's `housingStatus`), never a switch on
  the fake, because journeys share it in parallel.
- The other providers are not faked. HubSpot, Resend, PostHog and the meetings calendar run as the
  API's own stand-ins in `Test` (no keys), and Entra still points at the dev tenant from
  `appsettings.json` (no onboarding call uses it). The bank list comes from HubSpot, which `Test`
  lacks, so `stack/start-api.ts` inserts the banks from `settings.ts` into `platform.bank` at the
  start of each run.
- Every journey runs in WebKit (`phone-webkit`), since most customers are on an iPhone. Chromium
  (`desktop`, `phone`) runs only the happy path, by `testMatch` in `playwright.config.ts`.
- Journeys run against a plain-http build, which sets no `Secure` cookie or https-only header,
  since WebKit sends neither back to http. A journey cannot prove those attributes.
- Ports, URLs and secrets live in `stack/settings.ts` only.

Writing a journey:

- Import `test` and `expect` from `fixtures/test.ts`, never from `@playwright/test`. Each test gets
  its own customer (phone, email, IP), so journeys run in parallel and never share a customer, its
  rows or its rate limit.
- A journey fails when its page logs an uncaught error or a `console.error`. The happy path logs
  none, so an error is a regression or needs a named exception in `fixtures/test.ts`.
- Select by role and the Paraglide message the page renders (`~/paraglide/messages.js`), never by
  test id, class or literal copy.
- Onboarding journeys walk `ONBOARDING_STEPS` through `onboarding/fillers.ts`. Never list the
  steps again in a journey.

Keeping journeys current:

- Changing an onboarding step (`src/features/onboarding/**`, `src/routes/onboarding/**`) or the
  Raadtilbolig mapper updates the matching filler, home or journey in the same PR.
  The Raadtilbolig cases and their test levels are in
  [`raadtilbolig.md`](../../../docs/api/reference/raadtilbolig.md#tests-and-fixtures).

## Run

`pnpm test` runs Vitest only. Journeys need Docker running and the .NET 10 SDK. The first time,
install the browsers with `pnpm --filter @finobo/web exec playwright install chromium webkit`.
From the repo root:

```
pnpm --filter @finobo/web test:e2e                         # everything: phone-webkit, plus the happy path on desktop and phone
pnpm --filter @finobo/web test:e2e onboarding/             # one suite
pnpm --filter @finobo/web test:e2e --project desktop --ui  # one project, watch it
```

Each run removes the `finobo-e2e` compose project and its volume, then builds fresh. Ports
(3100, 4101, 4102, 8522), Postgres and the fake are separate from the dev stack. Build output
(`apps/api/**/bin`, `apps/web/.output`, `src/paraglide`) is shared with the checkout, so run from
a worktree when a dev stack is up. Two e2e runs at once replace each other's database.

The Postgres container stays up after the run so you can look inside it on port 8522; the next
run removes it. If a run says a port "is already used", a crashed run left a process behind.
Find it with `lsof -i :4101` (or 3100, 4102) and stop that PID.

## Debug a failure

The API logs nothing in `Test`. Open the Playwright trace, which is kept on failure under
`test-results/` (`pnpm --filter @finobo/web exec playwright show-trace <trace.zip>`), and read the
fake's stderr lines in the run output: an unknown call shows as `no fake for METHOD PATH`.

## Add an onboarding journey

1. Add a spec to `onboarding/` that imports `test` and `expect` from `../fixtures/test.ts`.
2. Call `walkOnboarding` with the home this journey's address finds. To stop at a step, pass
   its path as `stopAt`, the second argument: the walk ends on that page without filling it.
   To go on after the journey's own steps, call `walkOnboardingFrom` with the path of the page it is on.
3. Need a different answer than the fillers give (one adult, another salary)? Add the field to
   `JourneyContext` in `onboarding/walk.ts` and read it in the one filler that uses it.

## Add a home

Add a file to `fakes/homes/` and list it in `HOMES`. Use an invented address; never commit a real
household's property or loans.

For a provider failure, give the home a `housingStatus` (as `lookup-down.ts` does), and
`v3/bolig` answers that status instead of the payload ([the rule](#rules)). An address no home
holds already gets the 404 Raadtilbolig gives an unknown search.

## Add a suite

Make a folder beside `onboarding/` (for example `dashboard/`) and import the shared `test`. A
journey that needs a customer who has been through onboarding calls `walkOnboarding` first. A
new provider call adds a route to `fakes/server.ts`. The first suite that never calls the API adds
an `E2E_STACK=web` switch to `webServer` in `playwright.config.ts`, so it starts the web app alone.

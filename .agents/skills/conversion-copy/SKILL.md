---
name: conversion-copy
description: Copy and conversion rules for the onboarding funnel, signup/login and dashboard. Use when writing user-facing copy there or changing a step, field, call to action, funnel event or experiment.
---

# Conversion copy

## When to use

- TRIGGER when writing or changing user-facing copy there; changing a step's order, fields or call to action; adding a funnel event or an experiment.
- SKIP developer docs, error codes, admin text.

The funnel is `apps/web/src/features/onboarding/` (address, purpose, debt, bank, household, income, expenses, contact, economic check, result with booking card) plus `features/auth/`. About 90% of traffic is mobile: write and check at phone width first.

## Funnel copy

- **Economic check is frozen.** Its loss line, fallback and button labels (`onboarding_economic_check_*`, `onboarding_advisor_economic_check*`) match the reference `laaneberegner-v4-azure` word for word; loss framing there lifted conversion about 120%. Never rewrite, A/B or "improve" them without the team's explicit decision. Enforced by the inline snapshot in `packages/i18n/src/messages.test.ts`.
- Never invent numbers, savings or claims. A figure in copy comes from the calculation or a cited source.
- Voice and Danish wording follow the `finobo-brand` tone-of-voice and Danish proofreading skills when available; not restated here.
- One ask per step. If a step needs two decisions, it is two steps or one is deferred.
- Danish is primary: write `da.json` first. English is compiled but not served (PLAT-740), so an `en.json` key is not required until English is turned on. Copy lives in the catalogs, never inline.
- Field labels are the question in plain words ("Hvad tror du, din bolig er værd?"); the placeholder is an example, never the label.
- Helper text says what the answer is used for, or what we already fetched for them; say it before the error, not after.
- One primary action per screen. A new CTA names its outcome in a verb (`onboarding_result_cta`: "Vælg tid til gratis økonomitjek"); the existing step CTAs ("Fortsæt", "Gem & fortsæt") stay unless the team decides otherwise.
- Errors say what to do next and never blame the user ("Prøv igen" beats "Ugyldigt input").
- Prefer an honest reason over a promise: `onboarding_address_helper` ("Vælg din adresse fra listen. Så henter vi automatisk boligtype, størrelse og værdi.") beats "Det tager kun et øjeblik".

## Form friction

- Ask only what the next result needs. Anything deferrable (phone, extra loan detail) moves later or is prefilled from the address lookup.
- Prefill and default from registers and earlier answers; show a source label ("Fundet i offentlige registre") and let the user correct it.
- Set `inputMode`, `autoComplete` and `type` per field (numeric, `tel`, `email`); amounts and areas open the numeric keypad.
- Forms validate on submit (TanStack Form `validators: { onSubmit }`, the existing pattern); keep what the user typed on error, never clear a field.
- Optional steps (bank) offer a visible skip link; Continue still waits for the answer.
- Progress stays visible and honest: do not add or reorder counted steps without updating `lib/steps.ts` and the progress copy.
- Signup/login: one field per concept, no confirm-email field.

## Measuring

- Every new step or CTA gets its event through `lib/tracking.ts` and `~/lib/analytics/events`; components name the moment, never a vendor. Steps send `calculator_step_completed` via `lib/step-events.ts`.
- A change to a converting step states its metric (step completion or funnel-to-booking) and where to read it in PostHog.
- Experiments are PostHog feature flags owned by marketing; read a flag only after statistics consent (`docs/posthog.md`). Reading the flag records the exposure.
- One change per experiment; no experiment on the economic check.

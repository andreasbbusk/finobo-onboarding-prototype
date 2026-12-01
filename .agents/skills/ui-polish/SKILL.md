---
name: ui-polish
description: Finobo's phone-first UI quality checklist. Use when building or reworking a screen or `@finobo/ui` component, or reviewing UI that feels off.
---

# UI polish

## When to use

- TRIGGER when building or reworking a screen or a `@finobo/ui` component, or reviewing UI that "feels off", cheap or generic.
- SKIP copy-only changes (`conversion-copy`), worst-case data (`break-ui`), layout sizing (`docs/design/layout.md`).

Check at 375px first (about 90% of traffic is mobile web), then widen. Sizing: [`docs/design/layout.md`](../../../docs/design/layout.md). Worst-case data: `break-ui`. Brand visuals: the `finobo-brand` visual-identity skill. Express every fix in Tailwind v4, `@finobo/ui` and `@finobo/tokens`; no second styling system.

## Speed

- Acknowledge every tap within 100 ms with a pressed state (`active:scale-[0.97]`, colour shift) before any request starts.
- Data comes from the route loader (`ensureQueryData`), not from an effect after paint. Links keep the router default `preload: 'intent'`; a link that opts out says why.
- Navigate with the old screen visible; skeleton only the part still loading, and dim stale data rather than blank it.
- Skeletons match the final layout (same heights, no layout shift when data lands). Nothing under `PENDING_DELAY_MS` (200 ms) shows a spinner or skeleton.
- Optimistic update (`onMutate` + `setQueryData`, roll back on error) where failure is rare: toggles, consents, saves.

## No negative peaks

- Never lose input: a failed submit keeps every field; a half-finished step survives a reload or back.
- Errors say what to do next and offer the retry in place; no dead ends, no raw codes.
- Prefer undo over a confirm dialog; confirm only what cannot be undone.

## States

- Build all five: loading, empty, error, disabled, pending submit. `Skeleton` for content, `Spinner` inside the control that waits.
- A pending control shows its spinner only after `PENDING_DELAY_MS` and keeps it at least `PENDING_MIN_SHOWN_MS` once shown (`useDelayed`, `useHeld`), so no request flashes it.
- Pending submit disables the button and keeps its label. A funnel step disables Continue until its one required answer exists (the pattern in `AddressStep`, `BankStep`, `DebtStep`); a multi-field form validates on submit (`validators: { onSubmit }`) instead of disabling in advance.
- Empty uses `EmptyState` with the next action, never a blank area, never shown while loading.
- Errors sit next to the field (`FormField` error, `role="alert"`) or in `Alert`; state is never colour alone.
- Every interactive element has rest, hover, pressed, focus and disabled; hover styles sit behind `hover:` that only fires on hover-capable devices.

## Motion

- Motion explains: input landed, state changed, where something came from. No motion on typing, keyboard moves or high-frequency hover.
- 150ms colour/opacity for hover and press; app UI stays under about 300 ms. Name properties (`transition-colors`, `transition-[scale,opacity]`), never `transition-all`.
- Enter ease-out; exits shorter than enters; large panels use `--ease-panel`. A sheet leaves the way it came.
- Every transform or slide has a `motion-reduce:` branch (see Drawer, Toast, Checkbox). Motion never carries the only feedback.

## Mobile feel

- Tap targets at least 44px: `min-h-touch` / `size-11` (`--spacing-touch`). A smaller visible control gets a padded hit area; hit areas never overlap.
- Pin to the bottom with `pb-[max(1rem,env(safe-area-inset-bottom))]` (see Toast, `OnboardingFooter`). Full-height screens use `min-h-dvh`; a bar that must not jump with the URL bar uses `svh`.
- Amount, age, postcode and OTP set `inputMode="numeric"`; phone `type="tel"`; every field sets `autoComplete`. Inputs are at least 16px or iOS zooms on focus.
- A sticky primary action stays reachable with the keyboard open and never covers the focused field.
- Browser back closes the topmost layer (sheet, dialog) first and never traps the user; no gesture without a button alternative. No haptics: this is web.

## Accessibility

- Visible focus everywhere: `focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2`. Sticky bars never hide the focused element (`scroll-padding`).
- Native element first: a clickable `div` is a bug. Every input has a `Label`; every icon-only control has an accessible name (`IconButton` `aria-label`); decorative `Icon` has no `title`.
- Errors use `role="alert"`; async results use a polite live region.

## Numbers and Danish formatting

- Format with `Intl` and the Paraglide locale: `new Intl.NumberFormat(getLocale())`, `Intl.DateTimeFormat(getLocale(), ...)`. Never hand-build separators or hardcode `da-DK`.
- Danish output is `1.250.000` (dot thousands, comma decimals); amounts read `1.250.000 kr.`: the unit comes from a Paraglide `*_unit` message, joined with a non-breaking space (`\u00A0`).
- Amounts, counters, timers and CVR use `tabular-nums`; headings `text-balance`, body `text-pretty`. Percentages use `style: 'percent'`; lists `Intl.ListFormat`.

## Craft

- Nested radii are concentric: outer = inner + padding (`rounded-2xl` card around `rounded-xl` content with `p-4`). Buttons and chips use `rounded-pill`; surfaces take radius from the token catalogue (`apps/storybook/src/stories/Shape.stories.tsx`).
- `Icon` (currentColor, one stroke weight per surface) at `size-4`/`size-5`/`size-6`, coloured by CSS state.
- Elevation from `shadow-*` tokens; borders for structure and state, not both on every card.

## Slop to avoid

- Purple/indigo gradients, gradient text, glows, more than one accent colour, pure black or untinted greys.
- Three equal icon-topped cards, every section the same shape, cards inside cards, everything centred, invented testimonials or numbers; replace a tell with real content.

Full reasoning and sources: github.com/mikemoller/premium-ui.

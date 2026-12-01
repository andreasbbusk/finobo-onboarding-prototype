# AGENTS.md — packages/tokens

Shared design tokens (CSS custom properties + JS exports) consumed by `ui` and web.

- Keep naming consistent and platform-agnostic.
- This is the home for design **values**. Flag hardcoded colours, spacing, or
  type elsewhere that should become tokens here.
- No business logic, no app/API imports.
- WCAG 2.1 AA is the floor.

## Rules

Layout, sizing and the Tailwind scale are in
[`docs/design/layout.md`](../../docs/design/layout.md). The token-side rules:

- Do **not** remap `--spacing-*`, `--radius-*`, `--text-sm`, `--text-xl`, or
  other Tailwind theme keys to brand numbers.
- Add a token only when Tailwind has no name for the concept: brand colour,
  `--radius-pill`, `--spacing-touch`. Those extend the scale; they do not
  rename it.

## Catalog

The values are in `packages/tokens/src/tokens.css`. Which surface gets which radius, and which
type role maps to which size and weight, follows from those values and from the `@finobo/ui`
components that use them.

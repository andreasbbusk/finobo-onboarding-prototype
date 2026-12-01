# AGENTS.md — packages/tokens

Shared design tokens (CSS custom properties + JS exports) consumed by `ui`, web,
and storybook.

- Keep naming consistent and platform-agnostic.
- This is the home for design **values**. Flag hardcoded colours, spacing, or
  type elsewhere that should become tokens here.
- No business logic, no app/API imports.
- WCAG 2.1 AA is the floor. Contrast and axe checks run through Storybook
  addon-a11y in Vitest (`pnpm --filter @finobo/storybook test`).

## Rules

Layout, sizing and the Tailwind scale are in
[`docs/design/layout.md`](../../docs/design/layout.md). The token-side rules:

- Do **not** remap `--spacing-*`, `--radius-*`, `--text-sm`, `--text-xl`, or
  other Tailwind theme keys to brand numbers.
- Add a token only when Tailwind has no name for the concept: brand colour,
  `--radius-pill`, `--spacing-touch`. Those extend the scale; they do not
  rename it.

## Catalog

Which surface gets which radius, and which type role maps to which size and
weight, lives in Storybook — not here.

- Shape: `apps/storybook/src/stories/Shape.stories.tsx`
- Type: `apps/storybook/src/stories/Typography.stories.tsx`
- Colour: `apps/storybook/src/stories/Colors.stories.tsx`
- Values: `packages/tokens/src/tokens.css`

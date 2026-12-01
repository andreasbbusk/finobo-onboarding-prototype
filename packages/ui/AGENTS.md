# AGENTS.md — packages/ui

Shared, presentational React component library (Base UI + CVA + Tailwind),
consumed by web and storybook.

- **No business logic, no API calls, no data access, no app imports.**
- Use `@finobo/tokens` for colours/spacing/typography — no hardcoded values that
  should be tokens.
- Spacing, sizing, and radius use Tailwind's default 4px scale. Type uses named
  roles (`text-h4`, not `text-xl`). Look is global; layout stays at the call
  site. Catalog: `apps/storybook/src/stories/Shape.stories.tsx` and
  `Typography.stories.tsx`. Rules: `packages/tokens/AGENTS.md`.
- A component that renders an amount, count or date formats it with `Intl` in the locale it is
  given, never truncates it, and takes plurals from a message, not a hand-built string.
- Enforce accessibility and composability. Every component has a Vitest test and a
  Storybook story.

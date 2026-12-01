# AGENTS.md — apps/storybook

Vite Storybook (port 6006) documenting `@finobo/ui` with `@finobo/tokens`.

- Stories and docs only — no business logic, no data access.
- New `@finobo/ui` components should land with a story here.
- A component that renders user data (names, amounts, counts, lists) has a `WorstCase` story next
  to its default one, built with the [`break-ui`](../../.agents/skills/break-ui/SKILL.md) skill. It
  is the regression check for overflow, plurals and empty states, so keep it when you fix a break.

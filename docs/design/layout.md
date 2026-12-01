# Layout and sizing rules

The one place for how the web app and `@finobo/ui` size and place things. Agent files,
the `finobo-review` skill and Storybook point here; add a rule here, not there.

## Fluid by default

A layout follows its content and its container. It never assumes a screen width.

- Widths come from the parent: `w-full`, fractions (`w-1/2`, `basis-1/3`), `flex-1`,
  `fr` tracks, `min-w-0`. Cap them with `max-w-*`; don't set them with `w-*`.
- A row of buttons sizes each button from its content (`basis-auto`). Only the one that fills
  the rest takes a share (`flex-1 basis-0`, with a `min-w-*` floor). A button's content
  changes after layout: a pending spinner slides in beside the label, a translation runs
  longer. A button held to a share can't make room, so its label re-wraps or the spinner is
  squeezed. A button sized from its content grows, and its neighbour gives way.
  `StepFooter` is the pattern.
- Grid tracks that hold content shrink: `minmax(0,1fr)`, `minmax(0,20rem)`, `auto`. A bare
  length (`grid-cols-[1fr_27.5rem]`) is a fixed column and does not shrink.
- Heights come from content. When something has no intrinsic height (a chart, an image
  box), give it an `aspect-*`, not an `h-*`, and bound it with `min-h-*` / `max-h-*` when
  the ratio alone would make it too short on a phone or too tall on a wide screen.
- Viewport height uses the dynamic units Tailwind already names: `min-h-dvh`, `h-svh`.
  Arbitrary viewport fractions (`min-h-[95svh]`, `max-h-[90dvh]`) are fine — they are
  relative, not fixed.
- Floating surfaces (popover, menu, select) cap at `max-w-(--available-width)`, which Base
  UI sets, so a fixed `w-72` can't run off a 320px phone.
- Text measure uses `ch` (`max-w-[60ch]`) or `max-w-*`, and wraps with `text-balance` /
  `text-pretty`.
- Size against the container when a component lives in containers of different widths:
  `@container` and `cqi` (see `OtpInput`), not a breakpoint guess.

## Hardcoded sizes are a review blocker

A fixed width, height or position — `w-72`, `h-80`, `w-[26.25rem]`, `style={{ width }}`,
`grid-cols-[1fr_440px]` — blocks a review unless the line carries a comment saying why
it can't be fluid. Reasons that hold:

- An intrinsic or third-party size: a 44px touch target (`--spacing-touch`), an icon, a
  third-party widget that sets its own height (Trustpilot).
- A shell dimension the whole app hangs off: the sidebar rail (`--sidebar-width`).
- A floor that keeps a component usable: a calendar grid's `min-w-72`.

"It looked right in the design" is not a reason. The design is one width; the app runs at
all of them.

Small fixed sizes inside a component — `size-4` icons, `h-11` controls, `p-4` — are the
scale working as intended, not hardcoding. The rule is about layout boxes.

A deviation that can't be fixed in the PR that finds it, and has no reason that holds, is
filed as a subtask under [PLAT-704](https://finobo-aps.atlassian.net/browse/PLAT-704), the
tracker for layout deviations.

## The Tailwind scale

Tailwind v4's default ladders are the design system. Use them as they ship.

| Ladder | Step | Examples |
| --- | --- | --- |
| Spacing and sizing (`p`, `m`, `gap`, `w`, `h`, `size`, `inset`) | `--spacing` = 0.25rem (4px); `n` = n × 4px, half steps allowed | `p-4` 16px, `gap-6` 24px, `size-4.5` 18px, `max-w-236` 944px |
| Container widths | named | `max-w-sm` 24rem, `max-w-xl` 36rem, `max-w-2xl` 42rem, `max-w-5xl` 64rem |
| Radius | named | `rounded-md` 6px, `rounded-xl` 12px, `rounded-2xl` 16px, `rounded-pill` |
| Type | named roles from `@finobo/tokens` | `text-display` 72px, `text-h1` 48 … `text-h6` 16, `text-body` 16, `text-small` 14, `text-caption` 12 |
| Line height | relative names | `leading-tight` 1.25, `leading-snug` 1.375, `leading-normal` 1.5 |
| Breakpoints | min-width | `sm` 40rem, `md` 48rem, `lg` 64rem, `xl` 80rem |

- Pick the nearest step. Don't add a second scale with arbitrary values: `p-[13px]`,
  `rounded-[20px]`, `text-[28px]`, `leading-[34px]` are blocked like any hardcoded size.
- Don't remap `--spacing-*`, `--radius-*` or other Tailwind theme keys to brand numbers.
- Type uses named roles (`text-h3`, not `text-2xl`). A heading that grows steps its role
  at a breakpoint (`text-h3 lg:text-h2`).
- The exception is a display figure that must fit one line: it may size against its container
  with `cqi`, capped at `--text-display`, and size its unit in `em` (see `ResultHero`).
- Add a token only when Tailwind has no name for the concept (`--radius-pill`,
  `--spacing-touch`). It extends the scale; it does not rename it. Token rules live in
  [`packages/tokens/AGENTS.md`](../../packages/tokens/AGENTS.md).
- Arbitrary values that are not lengths are fine: `grid-cols-[1fr_auto]`, `calc()` on a
  CSS variable, `env(safe-area-inset-bottom)`, an easing curve.

## Where things go

Look is global: type role, weight, colour, radius, shadow live in `@finobo/ui` and
`@finobo/tokens`. Layout stays at the call site: `flex`, `gap`, `w-*`, `m-*`.

Which surface takes which radius and which role maps to which size is catalogued in
Storybook: `apps/storybook/src/stories/Shape.stories.tsx` and `Typography.stories.tsx`.

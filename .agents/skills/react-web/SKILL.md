---
name: react-web
description: React performance and component-API checklist for `apps/web` and `packages/ui`. Use when writing or reviewing a component, hook, route loader or query.
---

# React in apps/web and packages/ui

## When to use

- TRIGGER when writing or reviewing a component, hook, route loader or query where render cost, data waterfalls, bundle size or props shape matter (new screen, list, form, shared component).
- SKIP copy or style-only edits, server functions without UI, tests.

Stack rules live in [`apps/web/AGENTS.md`](../../../apps/web/AGENTS.md) and the AGENTS.md files beside the code: [`routes/`](../../../apps/web/src/routes/AGENTS.md) (route rules), [`features/`](../../../apps/web/src/features/AGENTS.md) (server fns) and [`lib/query/`](../../../apps/web/src/lib/query/AGENTS.md) (`ensureQueryData`, `useSuspenseQuery`); this list adds only what they omit. About 90% of traffic is mobile: a slow render or a big bundle is paid on a phone.

## Data loading

- A query a screen needs on first paint is `ensureQueryData` in the route `loader`, not a `useEffect` or a component fetch.
- Independent loader queries run in one `Promise.all` (see `routes/_app/profile.tsx`); never `await` one before starting the next.
- A query that depends on another's result starts in the loader after that result, not in a child component that mounts later.
- Share one `queryOptions` factory between loader and component so the cache key is identical.
- Prefetch the next step on intent: `Link` `preload="intent"`, or `queryClient.prefetchQuery` from `onPointerEnter`/`onFocus`.
- Await inside the branch that needs the value; check cheap sync conditions before awaiting.

## Rendering

- Derive values during render (or `useMemo` for real cost).
- Run interaction logic in the event handler, not in an effect that watches state.
- `memo`, `useMemo` and `useCallback` only after a measured problem or to keep a prop stable for a memoized child; skip them for primitives and cheap expressions.
- Key list items by a stable id, never the index when items reorder, insert or hold state.
- Hoist constant objects, arrays and static JSX out of the component so props stay referentially stable.
- Read a store or form value where it is used; select the narrowest Zustand slice, and use `form.Subscribe` with a selector rather than re-rendering the whole form.
- Pass a function to `useState` for expensive initial values; use functional `setState` when the next value depends on the last.
- Render conditionals with a ternary or `Boolean(x) &&`; `0 && <X />` prints `0`.
- Wrap non-urgent updates in `startTransition`; use `useDeferredValue` for a filter or search box over a long list.
- Long off-screen lists get `content-visibility: auto` before any virtualization.

## Bundle

- Route code splits by route; load a heavy widget (chart, map, editor, date picker) with `React.lazy` behind `Suspense`, or a dynamic `import()` inside the handler that needs it.
- Add a dependency only when the platform and installed packages cannot do it; check its size first.
- Import icons by name from `lucide-react` (`import { Check } from 'lucide-react'`); never `import * as`, never a dynamic icon name map.
- Import from the package entry that ships tree-shakeable ESM; do not create new barrel files inside `features/`.
- Load analytics and logging after hydration, off the critical path.

## Composition

- A second or third boolean prop that switches layout or behavior becomes children or an explicit variant component (`<Card.Header>`, `<PrimaryButton>`), not another flag.
- A component with several parts is compound: a root that owns state and context, parts that read it via `use(Context)`.
- Take `children` or slot props over `renderX` callbacks; use a render prop only when the parent must pass data in.
- Lift shared state into the nearest common parent or provider; siblings never reach into each other.
- A provider exposes `{ state, actions }`; consumers do not know whether it is Zustand, Query or `useState`.
- React 19: `ref` is a plain prop (no `forwardRef`), and `use(Context)` replaces `useContext`.
- Variants of a `@finobo/ui` component go through its CVA `variants`, not ad hoc `className` strings at the call site.

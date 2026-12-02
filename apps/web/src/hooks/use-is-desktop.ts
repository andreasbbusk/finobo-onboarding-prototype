import { useSyncExternalStore } from 'react'

/** Tailwind's `lg`, in rem like the CSS, so both agree on which layout is showing. */
const DESKTOP_QUERY = '(width >= 64rem)'

function subscribe(onChange: () => void) {
  const list = window.matchMedia(DESKTOP_QUERY)
  list.addEventListener('change', onChange)
  return () => list.removeEventListener('change', onChange)
}

/** The server answers `false`, so a page starts as mobile until hydration. */
export function useIsDesktop(): boolean {
  return useSyncExternalStore(
    subscribe,
    () => window.matchMedia(DESKTOP_QUERY).matches,
    () => false,
  )
}

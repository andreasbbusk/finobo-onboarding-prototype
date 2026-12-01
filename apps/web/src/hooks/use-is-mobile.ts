import { useSyncExternalStore } from 'react'

/** Tailwind's `max-md`, in rem like the CSS, so both agree on which layout is showing. */
const MOBILE_QUERY = '(width < 48rem)'

function subscribe(onChange: () => void) {
  const list = window.matchMedia(MOBILE_QUERY)
  list.addEventListener('change', onChange)
  return () => list.removeEventListener('change', onChange)
}

/** The server answers `false`, so a page starts as desktop until hydration. */
export function useIsMobile(): boolean {
  return useSyncExternalStore(
    subscribe,
    () => window.matchMedia(MOBILE_QUERY).matches,
    () => false,
  )
}

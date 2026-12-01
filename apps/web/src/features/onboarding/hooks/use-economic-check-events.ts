import { useEffect, useState } from 'react'

import { economicCheckTracking } from '../lib/tracking'

/** Sends the economic check's view, and its abandon when the user leaves the step, closes or hides the tab unanswered. */
export function useEconomicCheckEvents() {
  const [events] = useState(economicCheckTracking)

  useEffect(() => {
    events.view()
    const onPageHide = () => events.leave('pagehide')
    const onVisibilityChange = () => {
      if (document.visibilityState === 'hidden') events.leave('visibility')
    }
    window.addEventListener('pagehide', onPageHide)
    document.addEventListener('visibilitychange', onVisibilityChange)
    return () => {
      window.removeEventListener('pagehide', onPageHide)
      document.removeEventListener('visibilitychange', onVisibilityChange)
      events.leave('unmount')
    }
  }, [events])

  return events
}

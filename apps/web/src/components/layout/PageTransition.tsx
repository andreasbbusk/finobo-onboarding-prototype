import { useMatches } from '@tanstack/react-router'
import { type ReactNode, useState } from 'react'

// Keyed on the leaf route, so moving between two pages of one route does not re-run the fade.
export function PageTransition({ children }: { children: ReactNode }) {
  const routeId = useMatches({ select: (matches) => matches.at(-1)?.routeId ?? '' })
  const [shown, setShown] = useState({ routeId, hasNavigated: false })

  if (routeId !== shown.routeId) {
    setShown({ routeId, hasNavigated: true })
  }

  return (
    <div key={routeId} className={`flex flex-1 flex-col ${shown.hasNavigated ? 'page-enter' : ''}`}>
      {children}
    </div>
  )
}

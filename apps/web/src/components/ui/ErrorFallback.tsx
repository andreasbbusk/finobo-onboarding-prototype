import * as Sentry from '@sentry/react'
import { useEffect } from 'react'
import { m } from '~/paraglide/messages.js'

interface ErrorFallbackProps {
  error: unknown
  reset: () => void
  className?: string
}

export function ErrorFallback({ error, reset, className = 'min-h-screen' }: ErrorFallbackProps) {
  useEffect(() => {
    Sentry.captureException(error)
  }, [error])

  return (
    <div className={`flex ${className} flex-col items-center justify-center gap-4 p-8 text-center`}>
      <h2 className="text-xl font-semibold">{m.error_title()}</h2>
      <p className="text-sm text-gray-500">{m.error_description()}</p>
      <button
        type="button"
        onClick={reset}
        className="rounded-pill bg-primary px-4 py-2 text-sm text-primary-foreground hover:opacity-90"
      >
        {m.error_retry()}
      </button>
    </div>
  )
}

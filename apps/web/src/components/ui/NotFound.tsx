import { Link } from '@tanstack/react-router'

import { m } from '~/paraglide/messages.js'

export function NotFound() {
  return (
    <div className="flex min-h-screen flex-col items-center justify-center gap-4 p-8 text-center">
      <h2 className="text-xl font-semibold">{m.not_found_title()}</h2>
      <p className="text-sm text-gray-500">{m.not_found_description()}</p>
      <Link
        to="/onboarding"
        className="rounded-pill bg-primary px-4 py-2 text-sm text-primary-foreground hover:opacity-90"
      >
        {m.not_found_home()}
      </Link>
    </div>
  )
}

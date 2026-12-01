import { createFileRoute, redirect } from '@tanstack/react-router'

import { redirectRootVisitor } from '~/lib/auth/session-guards.functions'

export const Route = createFileRoute('/')({
  beforeLoad: async ({ search }) => {
    await redirectRootVisitor()
    // Onboarding's first-touch attribution reads the UTM and click-ID tags from this query.
    throw redirect({ to: '/onboarding', search })
  },
})

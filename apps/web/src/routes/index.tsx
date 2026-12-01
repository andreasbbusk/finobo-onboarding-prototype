import { createFileRoute, redirect } from '@tanstack/react-router'

export const Route = createFileRoute('/')({
  beforeLoad: ({ search }) => {
    // Onboarding's first-touch attribution reads the UTM and click-ID tags from this query.
    throw redirect({ to: '/onboarding', search })
  },
})

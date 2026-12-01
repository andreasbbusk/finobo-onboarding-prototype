import { createFileRoute } from '@tanstack/react-router'

import { redirectToFirstStep } from '~/features/onboarding/lib/steps'

export const Route = createFileRoute('/onboarding/')({
  beforeLoad: redirectToFirstStep,
})

import { createFileRoute } from '@tanstack/react-router'

import { PurposeStep } from '~/features/onboarding/components/steps/purpose/PurposeStep'

export const Route = createFileRoute('/onboarding/purpose')({
  component: PurposeStep,
})

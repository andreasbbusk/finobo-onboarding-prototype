import { createFileRoute } from '@tanstack/react-router'

import { ResultStep } from '~/features/onboarding/components/steps/result/ResultStep'

export const Route = createFileRoute('/onboarding/result')({
  component: ResultStep,
})

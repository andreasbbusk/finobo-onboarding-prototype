import { createFileRoute } from '@tanstack/react-router'

import { EconomicCheckStep } from '~/features/onboarding/components/steps/economic-check/EconomicCheckStep'

export const Route = createFileRoute('/onboarding/economic-check')({
  component: EconomicCheckStep,
})

import { createFileRoute } from '@tanstack/react-router'

import { IncomeStep } from '~/features/onboarding/components/steps/economy/IncomeStep'

export const Route = createFileRoute('/onboarding/income')({
  component: IncomeStep,
})

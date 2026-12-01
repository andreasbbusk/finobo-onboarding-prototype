import { createFileRoute } from '@tanstack/react-router'

import { DebtStep } from '~/features/onboarding/components/steps/debt/DebtStep'

export const Route = createFileRoute('/onboarding/debt')({
  component: DebtStep,
})

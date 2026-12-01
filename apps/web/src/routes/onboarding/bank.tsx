import { createFileRoute } from '@tanstack/react-router'

import { BankStep } from '~/features/onboarding/components/steps/bank/BankStep'

export const Route = createFileRoute('/onboarding/bank')({
  component: BankStep,
})

import { createFileRoute } from '@tanstack/react-router'

import { ExpensesStep } from '~/features/onboarding/components/steps/economy/ExpensesStep'

export const Route = createFileRoute('/onboarding/expenses')({
  component: ExpensesStep,
})

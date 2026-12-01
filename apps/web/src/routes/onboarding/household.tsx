import { createFileRoute } from '@tanstack/react-router'

import { HouseholdStep } from '~/features/onboarding/components/steps/household/HouseholdStep'

export const Route = createFileRoute('/onboarding/household')({
  component: HouseholdStep,
})

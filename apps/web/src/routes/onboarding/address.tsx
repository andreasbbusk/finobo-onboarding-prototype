import { createFileRoute } from '@tanstack/react-router'

import { AddressStep } from '~/features/onboarding/components/steps/address/AddressStep'

export const Route = createFileRoute('/onboarding/address')({
  component: AddressStep,
})

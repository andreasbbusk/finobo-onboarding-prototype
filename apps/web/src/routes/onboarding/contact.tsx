import { createFileRoute } from '@tanstack/react-router'

import { ContactStep } from '~/features/onboarding/components/steps/contact/ContactStep'
import {
  contactSearchSchema,
  requireContactView,
} from '~/features/onboarding/components/steps/contact/contact-view'

export const Route = createFileRoute('/onboarding/contact')({
  validateSearch: contactSearchSchema,
  beforeLoad: ({ search }) => requireContactView(search),
  component: ContactStep,
})

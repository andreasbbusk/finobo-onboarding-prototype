import { Button } from '@finobo/ui'
import { CircleCheck } from 'lucide-react'

import * as m from '~/paraglide/messages.js'

import { useEconomicCheckEvents } from '../../../hooks/use-economic-check-events'
import { useResultHero } from '../../../hooks/use-result-hero'
import { sendCheckAnswer } from '../../../onboarding.queries'
import { type EconomicCheck, useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingAdvisor, useOnboardingShell } from '../../shell/onboarding-shell-context'
import { economicCheckAdvisor } from './economic-check-advisor'

export function EconomicCheckStep() {
  const { goNext } = useOnboardingShell()
  const { result, savings } = useResultHero()
  const firstName = useOnboardingStore((state) => state.contact.firstName.trim())
  const setEconomicCheck = useOnboardingStore((state) => state.setEconomicCheck)
  const events = useEconomicCheckEvents()
  const answered = useOnboardingStore((state) => state.economicCheck !== null)
  const advisor = economicCheckAdvisor({ firstName, savings: result?.savings })
  useOnboardingAdvisor(advisor.message, 'economic-check', { emphasis: advisor.emphasis })

  // Not awaited: the result never waits on the answer's call. The step stays mounted through the fade out, so `answered` disables both buttons against a second, contradicting answer.
  function answer(answer: NonNullable<EconomicCheck>) {
    // Sent even when the calculation failed, since the API captures the answer's analytics events; it queues the answer for HubSpot only with a shown figure.
    void sendCheckAnswer(answer === 'accepted', useOnboardingStore.getState().contact, savings.data)
    events.answer(useOnboardingStore.getState(), answer)
    setEconomicCheck(answer)
    goNext?.()
  }

  return (
    <div className="flex flex-1 flex-col gap-6">
      <section className="bg-card flex flex-col gap-6 rounded-2xl p-4">
        <p className="text-small text-muted-foreground text-center">
          {m.onboarding_economic_check_body()}
        </p>
        <div className="flex flex-col gap-3">
          <Button
            variant="secondary"
            size="lg"
            className="w-full"
            disabled={answered}
            onClick={() => answer('accepted')}
          >
            <CircleCheck aria-hidden className="size-5" />
            {m.onboarding_economic_check_accept()}
          </Button>
          <Button
            variant="outline"
            size="lg"
            className="w-full"
            disabled={answered}
            onClick={() => answer('declined')}
          >
            {m.onboarding_economic_check_decline()}
          </Button>
        </div>
      </section>
    </div>
  )
}

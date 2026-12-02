import { Button, IconButton } from '@finobo/ui'
import { Minus, Plus } from 'lucide-react'
import { useId } from 'react'

import * as m from '~/paraglide/messages.js'

import { HOUSEHOLD_LIMITS } from '../../../lib/household'
import { useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingAdvisor, useOnboardingShell } from '../../shell/onboarding-shell-context'
import { StepFooter } from '../../shell/StepFooter'

const STEP_BUTTON = 'relative size-9 after:absolute after:-inset-1'

interface CounterProps {
  label: string
  value: number
  min: number
  max: number
  decreaseLabel: string
  increaseLabel: string
  onChange: (value: number) => void
}

function Counter({ label, value, min, max, decreaseLabel, increaseLabel, onChange }: CounterProps) {
  const labelId = useId()
  return (
    <div role="group" aria-labelledby={labelId} className="flex items-center justify-between">
      <span id={labelId} className="text-body text-foreground font-medium">
        {label}
      </span>
      <div className="flex items-center gap-3">
        <IconButton
          variant="outline"
          aria-label={decreaseLabel}
          disabled={value <= min}
          focusableWhenDisabled
          onClick={() => onChange(value - 1)}
          className={STEP_BUTTON}
        >
          <Minus size={18} strokeWidth={2} aria-hidden />
        </IconButton>
        <span
          aria-live="polite"
          className="text-h5 text-foreground w-6 text-center font-bold tabular-nums"
        >
          {value}
        </span>
        <IconButton
          variant="outline"
          aria-label={increaseLabel}
          disabled={value >= max}
          focusableWhenDisabled
          onClick={() => onChange(value + 1)}
          className={STEP_BUTTON}
        >
          <Plus size={18} strokeWidth={2} aria-hidden />
        </IconButton>
      </div>
    </div>
  )
}

export function HouseholdStep() {
  useOnboardingAdvisor(m.onboarding_advisor_household(), 'household')
  const { goNext } = useOnboardingShell()
  const household = useOnboardingStore((state) => state.household)
  const patchHousehold = useOnboardingStore((state) => state.patchHousehold)
  const { adults, children } = HOUSEHOLD_LIMITS

  return (
    <div className="flex flex-1 flex-col gap-6">
      <section className="bg-card flex flex-col gap-4 rounded-2xl p-4 lg:p-6">
        <h2 className="text-h5 text-foreground font-bold">{m.onboarding_household_title()}</h2>
        <div className="flex flex-col gap-4 lg:gap-0 lg:divide-y lg:divide-rule lg:*:py-4">
          <Counter
            label={m.onboarding_household_adults()}
            value={household.adults}
            {...adults}
            decreaseLabel={m.onboarding_household_adults_decrease()}
            increaseLabel={m.onboarding_household_adults_increase()}
            onChange={(value) => patchHousehold({ adults: value })}
          />
          <Counter
            label={m.onboarding_household_children()}
            value={household.children}
            {...children}
            decreaseLabel={m.onboarding_household_children_decrease()}
            increaseLabel={m.onboarding_household_children_increase()}
            onChange={(value) => patchHousehold({ children: value })}
          />
        </div>
      </section>
      <StepFooter>
        <Button size="lg" disabled={!goNext} onClick={goNext} className="w-full">
          {m.onboarding_continue()}
        </Button>
      </StepFooter>
    </div>
  )
}

import { Button, Collapse, ErrorText, NumberStepper } from '@finobo/ui'
import { useQuery } from '@tanstack/react-query'
import { Check } from 'lucide-react'
import { useState } from 'react'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { onboardingErrorMessage } from '../../../lib/errors'
import { estimateRequest, EXPENSES_RANGE } from '../../../lib/expenses'
import type { Household } from '../../../lib/household'
import { fixedExpensesEstimateQuery } from '../../../onboarding.queries'
import { useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingAdvisor, useOnboardingShell } from '../../shell/onboarding-shell-context'
import { StepFooter } from '../../shell/StepFooter'

function basis({ adults, children }: Household, withIncome: boolean) {
  const grownUps =
    adults === 1 ? m.onboarding_expenses_one_adult() : m.onboarding_expenses_two_adults()
  const parts =
    children === 0
      ? [m.onboarding_expenses_without_children({ adults: grownUps })]
      : [
          grownUps,
          children === 1
            ? m.onboarding_expenses_one_child()
            : m.onboarding_expenses_children({ count: children }),
        ]
  if (withIncome) parts.push(m.onboarding_expenses_income())
  // One list, so the income joins the household with a comma rather than a second "og".
  const household = new Intl.ListFormat(getLocale(), { type: 'conjunction' }).format(parts)
  return `${m.onboarding_expenses_basis({ household })} ${m.onboarding_expenses_bills()}`
}

export function ExpensesStep() {
  useOnboardingAdvisor(m.onboarding_advisor_expenses(), 'expenses')
  const { goNext } = useOnboardingShell()
  const household = useOnboardingStore((state) => state.household)
  const income = useOnboardingStore((state) => state.income)
  const saved = useOnboardingStore((state) => state.fixedExpenses)
  const setFixedExpenses = useOnboardingStore((state) => state.setFixedExpenses)
  const request = estimateRequest(household, income)
  // A saved figure is shown ahead of the estimate, so the estimate is only asked for until then.
  const estimate = useQuery(fixedExpensesEstimateQuery(request, saved === null))
  // The user's own figure wins; until there is one, the field shows the estimate. Null is a cleared field.
  const [edited, setEdited] = useState<number | null>()
  const value = edited === undefined ? (saved ?? estimate.data ?? null) : edited
  // An estimate on its way, not one paused offline, which would lock the field until the connection is back.
  const pending = edited === undefined && value === null && estimate.isLoading

  function next() {
    if (value === null) return
    setFixedExpenses(value)
    goNext?.()
  }

  return (
    <div className="flex flex-1 flex-col gap-6">
      <section className="bg-card flex flex-col gap-4 rounded-2xl p-4 lg:p-6">
        <h2 className="text-h5 text-foreground font-bold">{m.onboarding_expenses_title()}</h2>
        <NumberStepper
          label={m.onboarding_expenses_label()}
          description={basis(household, request.income !== null)}
          value={value}
          unit={m.onboarding_expenses_unit()}
          {...EXPENSES_RANGE}
          placeholder={pending ? m.onboarding_expenses_pending() : m.onboarding_property_missing()}
          decreaseLabel={m.onboarding_expenses_decrease()}
          increaseLabel={m.onboarding_expenses_increase()}
          locale={getLocale()}
          disabled={pending}
          onChange={setEdited}
        />
        {edited === undefined && value === null ? (
          estimate.isError ? (
            <ErrorText role="alert">{onboardingErrorMessage(estimate.error)}</ErrorText>
          ) : pending ? (
            <p role="status" className="text-caption text-muted-foreground font-medium">
              {m.onboarding_expenses_loading()}
            </p>
          ) : null
        ) : null}
        {/* Only an unedited figure is ours to vouch for, and only once there is one.
            -mt-4 cancels the card's gap while shut, pt-4 sets it once open, so the card folds without a jump. */}
        <Collapse show={edited === undefined && value !== null} className="-mt-4">
          <p className="text-caption text-sage flex items-center gap-1.5 pt-4 font-medium">
            <Check size={14} strokeWidth={2.5} aria-hidden />
            {m.onboarding_expenses_confirm()}
          </p>
        </Collapse>
      </section>
      <StepFooter>
        <Button size="lg" disabled={!goNext || value === null} onClick={next} className="w-full">
          {m.onboarding_continue()}
        </Button>
      </StepFooter>
    </div>
  )
}

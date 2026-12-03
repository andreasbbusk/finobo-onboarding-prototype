import { Button, FormField, HelperText, Label, NumberInput } from '@finobo/ui'
import { useState } from 'react'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { focusFirstInvalid } from '../../../lib/focus-invalid'
import { BLANK_INCOME, INCOME_RANGE, type Income, isIncomeComplete } from '../../../lib/income'
import { useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingAdvisor, useOnboardingShell } from '../../shell/onboarding-shell-context'
import { StepFooter } from '../../shell/StepFooter'

function SalaryField({
  heading,
  value,
  error,
  onChange,
}: {
  heading?: string
  value: number | null
  error?: string
  onChange: (value: number | null) => void
}) {
  return (
    <fieldset className="flex flex-col gap-3">
      {heading ? (
        <legend className="text-body text-foreground mb-1 font-semibold">{heading}</legend>
      ) : null}
      <FormField className="[--field-gap:--spacing(3)]">
        <div className="flex flex-col gap-1">
          <Label className="text-body font-medium">{m.onboarding_income_salary_label()}</Label>
          <HelperText className="text-caption">{m.onboarding_income_salary_hint()}</HelperText>
        </div>
        <NumberInput
          value={value}
          unit={m.onboarding_debt_unit_monthly()}
          {...INCOME_RANGE}
          locale={getLocale()}
          rangeError={{
            tooLow: (limit) => m.onboarding_debt_number_min({ limit }),
            tooHigh: (limit) => m.onboarding_debt_number_max({ limit }),
          }}
          error={error}
          onChange={onChange}
        />
      </FormField>
    </fieldset>
  )
}

export function IncomeStep() {
  useOnboardingAdvisor(m.onboarding_advisor_income(), 'income')
  const { goNext } = useOnboardingShell()
  const household = useOnboardingStore((state) => state.household)
  const income = useOnboardingStore((state) => state.income)
  const patchIncome = useOnboardingStore((state) => state.patchIncome)
  const twoAdults = household.adults === 2
  // Errors show from the first continue on, so typing never starts with a warning.
  const [tried, setTried] = useState(false)

  function next() {
    if (isIncomeComplete(income, household)) return goNext?.()
    // Nothing entered is the same as skipping: the step is optional, so only a half-filled page is asked to finish.
    if (income.adult1 === null && income.adult2 === null) return skip()
    setTried(true)
    focusFirstInvalid()
  }

  // Clears a half-filled page, so a skipped step never sends one salary as the household's.
  function skip() {
    patchIncome(BLANK_INCOME)
    goNext?.()
  }

  const field = (adult: keyof Income, heading?: string) => (
    <SalaryField
      heading={heading}
      value={income[adult]}
      error={tried && income[adult] === null ? m.onboarding_income_salary_required() : undefined}
      onChange={(value) => patchIncome({ [adult]: value })}
    />
  )

  return (
    <div className="flex flex-1 flex-col gap-6">
      <section className="bg-card flex flex-col gap-4 rounded-2xl p-4 lg:p-6">
        <h2 className="text-h5 text-foreground font-bold">{m.onboarding_income_title()}</h2>
        {twoAdults ? (
          <div className="flex flex-col gap-4 lg:gap-8">
            {field('adult1', m.onboarding_income_adult({ number: 1 }))}
            {field('adult2', m.onboarding_income_adult({ number: 2 }))}
          </div>
        ) : (
          field('adult1')
        )}
      </section>
      <div className="mt-auto flex flex-col gap-3 lg:mt-2 lg:gap-7">
        <StepFooter
          secondary={
            goNext ? (
              <Button type="button" variant="outline" size="lg" onClick={skip}>
                {m.onboarding_skip_action()}
              </Button>
            ) : null
          }
        >
          <Button size="lg" disabled={!goNext} onClick={next} className="w-full">
            {m.onboarding_continue()}
          </Button>
        </StepFooter>
        {goNext ? (
          <p className="text-small text-muted-foreground text-center text-pretty lg:hidden">
            {m.onboarding_income_skip_prompt()}{' '}
            <button
              type="button"
              onClick={skip}
              className="text-foreground focus-visible:ring-ring cursor-pointer font-semibold underline decoration-current/40 underline-offset-2 hover:decoration-current focus-visible:ring-2 focus-visible:outline-none"
            >
              {m.onboarding_skip()}
            </button>
          </p>
        ) : null}
      </div>
    </div>
  )
}

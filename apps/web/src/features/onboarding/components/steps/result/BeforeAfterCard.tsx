import { Card } from '@finobo/ui'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import type { OnboardingResult, ResultHero } from '../../../lib/result'
import { debtInMillions, kroner } from '../../../lib/result-copy'
import { CalculationSheet } from './CalculationSheet'

export function BeforeAfterCard({ result, hero }: { result: OnboardingResult; hero: ResultHero }) {
  const { today, proposed } = result
  const locale = getLocale()
  const rows = [
    {
      label: m.onboarding_result_row_payment(),
      today: kroner(today.monthlyPayment, locale),
      proposed: kroner(proposed.monthlyPayment, locale),
    },
    {
      label: m.onboarding_result_row_loans(),
      today: today.loanCount,
      proposed: proposed.loanCount,
    },
    {
      label: m.onboarding_result_row_debt(),
      today: debtInMillions(today.totalDebt, locale),
      proposed: debtInMillions(proposed.totalDebt, locale),
    },
  ]

  return (
    <Card className="flex flex-col gap-4 p-6 lg:gap-6 lg:p-8">
      <div className="flex flex-col gap-1">
        <h2 className="font-heading text-h4 lg:text-h3 text-foreground text-balance font-semibold">
          {m.onboarding_result_compare_title()}
        </h2>
        <p className="text-body text-ink-muted text-pretty">
          {m.onboarding_result_compare_intro()}
        </p>
      </div>
      <div className="border-rule grid grid-cols-[1fr_auto_auto] gap-x-3 tabular-nums">
        <span className="text-small text-foreground border-rule col-span-3 grid grid-cols-subgrid border-b pb-2 text-right lg:pb-3 font-semibold">
          <span />
          <span className="text-ink-muted">{m.onboarding_result_compare_today()}</span>
          <span className="font-bold">{m.onboarding_result_compare_new()}</span>
        </span>
        {rows.map((row) => (
          <div
            key={row.label}
            className="border-rule col-span-3 grid grid-cols-subgrid items-baseline border-b py-3.5 last:border-b-0 last:pb-0"
          >
            <span className="text-body text-foreground">{row.label}</span>
            <span className="text-body text-ink-muted text-right whitespace-nowrap">
              {row.today}
            </span>
            <span className="text-body text-foreground text-right font-bold whitespace-nowrap">
              {row.proposed}
            </span>
          </div>
        ))}
      </div>
      <CalculationSheet result={result} hero={hero} />
    </Card>
  )
}

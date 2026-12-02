import { cn } from '@finobo/ui'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { debtTotal, type Loan } from '../../../lib/loans'
import { kroner } from '../../../lib/result-copy'

export function DebtTotal({ loans }: { loans: readonly Loan[] }) {
  const { count, sum } = debtTotal(loans)
  // Holds its place while empty, so the first debt typed fades the line in without moving the footer.
  return (
    <div
      aria-hidden={count === 0}
      className={cn(
        'flex items-baseline justify-between gap-3 px-1 transition-opacity duration-150 ease-out-strong',
        count === 0 && 'opacity-0',
      )}
    >
      <span className="text-small text-muted-foreground font-medium">
        {m.onboarding_debt_total({ count })}
      </span>
      <span className="text-h5 text-foreground font-bold leading-7 tabular-nums">
        {kroner(sum, getLocale())}
      </span>
    </div>
  )
}

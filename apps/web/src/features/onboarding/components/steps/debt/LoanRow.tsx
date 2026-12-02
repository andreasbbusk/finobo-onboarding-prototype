import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { isLoanComplete, type Loan } from '../../../lib/loans'
import { loanFacts, loanMissing, loanName } from './loan-copy'

interface LoanRowProps {
  index: number
  loan: Loan
  onEdit: () => void
}

export function LoanRow({ index, loan, onEdit }: LoanRowProps) {
  const number = index + 1
  const finished = isLoanComplete(loan)
  return (
    <button
      type="button"
      data-loan-row={loan.id}
      onClick={onEdit}
      className="bg-card hover:outline-secondary/50 active:outline-secondary focus-visible:ring-ring group flex w-full cursor-pointer items-center gap-3 rounded-2xl px-4 py-3 text-left outline-1 -outline-offset-1 outline-transparent transition-[outline-color,scale] duration-150 ease-out press focus-visible:ring-2 focus-visible:ring-offset-2 focus-visible:outline-none"
    >
      <span
        aria-hidden
        className="bg-sage-wash text-sage text-small grid size-9 shrink-0 place-items-center rounded-full font-bold"
      >
        {number}
      </span>
      <span className="flex min-w-0 flex-1 flex-col">
        <span className="text-body text-foreground font-semibold">
          {m.onboarding_debt_row_title({ number, kind: loanName(loan) })}
        </span>
        {finished ? (
          <FactLines facts={loanFacts(loan, getLocale())} />
        ) : (
          <span className="text-small text-muted-foreground leading-5 text-pretty">
            {loanMissing(loan)}
          </span>
        )}
      </span>
      <span className="text-small text-primary shrink-0 font-semibold underline-offset-4 group-hover:underline">
        {finished ? m.onboarding_debt_edit() : m.onboarding_debt_resume()}
      </span>
    </button>
  )
}

/** The debt on its own line, the rest of the figures under it. Two lines, whatever the width. */
function FactLines({ facts: [lead, ...rest] }: { facts: string[] }) {
  return (
    <>
      <span className="text-small text-foreground leading-5 font-medium tabular-nums">{lead}</span>
      {rest.length > 0 && (
        <span className="text-small text-muted-foreground truncate leading-5 tabular-nums">
          {rest.join(', ')}
        </span>
      )}
    </>
  )
}

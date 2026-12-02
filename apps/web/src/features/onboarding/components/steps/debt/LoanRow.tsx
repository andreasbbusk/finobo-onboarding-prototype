import { cn } from '@finobo/ui'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { isLoanComplete, type Loan } from '../../../lib/loans'
import { loanFactLines, loanFacts, loanMissing, loanName } from './loan-copy'

interface LoanRowProps {
  index: number
  loan: Loan
  onEdit: () => void
  /** The loan open in the editor beside the list. */
  selected?: boolean
  /** Names each figure and sets the debt on the right, for the list beside the editor. */
  detailed?: boolean
}

export function LoanRow({ index, loan, onEdit, selected, detailed }: LoanRowProps) {
  const number = index + 1
  const finished = isLoanComplete(loan)
  return (
    <button
      type="button"
      data-loan-row={loan.id}
      aria-current={selected ? 'true' : undefined}
      onClick={onEdit}
      className={cn(
        'bg-card hover:outline-secondary/50 active:outline-secondary focus-visible:ring-ring group flex w-full cursor-pointer items-center gap-3 rounded-2xl px-4 py-3 text-left outline-1 -outline-offset-1 outline-transparent transition-[outline-color,scale] duration-150 ease-out press focus-visible:ring-2 focus-visible:ring-offset-2 focus-visible:outline-none',
        detailed && 'items-start gap-3 px-4 py-3',
        selected && 'outline-secondary hover:outline-secondary outline-2 -outline-offset-2',
      )}
    >
      <span
        aria-hidden
        className="bg-sage-wash text-sage text-small grid size-9 shrink-0 place-items-center rounded-full font-bold"
      >
        {number}
      </span>
      <span className={cn('flex min-w-0 flex-1 flex-col', detailed && 'gap-1')}>
        <span className="text-body text-foreground font-semibold">
          {m.onboarding_debt_row_title({ number, kind: loanName(loan) })}
        </span>
        {!finished ? (
          <span className="text-small text-muted-foreground leading-5 text-pretty">
            {loanMissing(loan)}
          </span>
        ) : detailed ? (
          <NamedFacts loan={loan} />
        ) : (
          <FactLines facts={loanFacts(loan, getLocale())} />
        )}
      </span>
      <span className={cn('flex shrink-0 flex-col', detailed && 'items-end gap-1')}>
        {detailed && finished && (
          <span className="text-body text-foreground leading-6 font-bold tabular-nums">
            {loanFacts(loan, getLocale())[0]}
          </span>
        )}
        <span className="text-small text-primary font-semibold underline-offset-4 group-hover:underline">
          {finished ? m.onboarding_debt_edit() : m.onboarding_debt_resume()}
        </span>
      </span>
    </button>
  )
}

/** "Rente 1,5 % fast": the figure's name in muted ink, its value in ink. */
function NamedFacts({ loan }: { loan: Loan }) {
  return (
    <span className="flex flex-col gap-0.5">
      {loanFactLines(loan, getLocale()).map(({ label, text }) => (
        <span key={label} className="text-small text-ink-muted leading-5 tabular-nums">
          {label} <span className="text-foreground font-medium">{text}</span>
        </span>
      ))}
    </span>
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

import { cn } from '@finobo/ui'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { isLoanComplete, type Loan } from '../../../lib/loans'
import { KIND_TILES, loanFacts, loanMissing, loanName } from './loan-copy'

interface LoanRowProps {
  index: number
  loan: Loan
  onEdit?: () => void
  /** The loan open in the editor. */
  selected?: boolean
  /** Desktop: a finished loan shows only its balance; the terms are one click away. */
  detailed?: boolean
}

export function LoanRow({ index, loan, onEdit, selected, detailed }: LoanRowProps) {
  const number = index + 1
  const finished = isLoanComplete(loan)
  const Row = onEdit ? 'button' : 'div'
  const Icon = KIND_TILES[loan.kind ?? 'other'].Icon
  return (
    <Row
      type={onEdit ? 'button' : undefined}
      data-loan-row={loan.id}
      aria-current={selected ? 'true' : undefined}
      onClick={onEdit}
      className={cn(
        'bg-card group flex w-full items-center gap-3 rounded-2xl px-4 py-3 text-left outline-1 -outline-offset-1 outline-transparent lg:gap-4 lg:px-5 lg:py-4',
        onEdit &&
          'hover:outline-secondary/50 active:outline-secondary focus-visible:ring-ring cursor-pointer transition-[outline-color,scale] duration-150 ease-out press focus-visible:ring-2 focus-visible:ring-offset-2 focus-visible:outline-none',
        selected && 'outline-secondary hover:outline-secondary outline-2 -outline-offset-2',
      )}
    >
      {/* The same icon as the kind tile in the editor, so a row and its open card read as one loan. */}
      <span
        aria-hidden
        className="bg-sage-wash text-sage grid size-9 shrink-0 place-items-center rounded-xl lg:size-11"
      >
        <Icon size={20} strokeWidth={1.75} />
      </span>
      <span className={cn('flex min-w-0 flex-1 flex-col', detailed && 'gap-1')}>
        <span className="text-body text-foreground font-semibold">
          {m.onboarding_debt_row_title({ number, kind: loanName(loan) })}
        </span>
        {!finished ? (
          <span className="text-small text-muted-foreground leading-5 text-pretty">
            {loanMissing(loan)}
          </span>
        ) : !detailed ? (
          <FactLines facts={loanFacts(loan, getLocale())} />
        ) : null}
      </span>
      <span className={cn('flex shrink-0 flex-col', detailed && 'items-end gap-1')}>
        {detailed && finished && (
          <span className="text-body text-foreground lg:text-h5 leading-6 font-bold tabular-nums">
            {loanFacts(loan, getLocale())[0]}
          </span>
        )}
        {!selected && (!detailed || !finished) && (
          <span className="text-small text-primary font-semibold underline-offset-4 group-hover:underline">
            {finished ? m.onboarding_debt_edit() : m.onboarding_debt_resume()}
          </span>
        )}
        {selected && onEdit && (
          <span className="text-small text-muted-foreground group-hover:underline">
            {m.onboarding_debt_collapse()}
          </span>
        )}
      </span>
    </Row>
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

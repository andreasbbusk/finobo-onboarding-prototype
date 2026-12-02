import { calculateRefinancingRequestLoansMax } from '@finobo/api-contracts/generated/zod'
import { expand, swapInPlace } from '@finobo/ui'
import { AnimatePresence, motion } from 'motion/react'
import type { ReactNode } from 'react'

import * as m from '~/paraglide/messages.js'

import { useGlideHeight } from '../../../hooks/use-glide-height'
import { isLoanComplete, type Loan } from '../../../lib/loans'
import { DebtTotal } from './DebtTotal'
import { AddLoanButton } from './LoanList'
import { LoanRow } from './LoanRow'

/** From lg: every loan as a card, under Anne. Picking one opens it in the editor beside it. */
export function DesktopLoans({
  loans,
  selectedId,
  adding,
  open,
}: {
  loans: readonly Loan[]
  selectedId: string | null
  /** The open loan still needs filling in: starting another would strand it half done. */
  adding: boolean
  open: (id: string | null) => Promise<boolean>
}) {
  return (
    // Mounts in the aside, outside the step area, so it fades in itself.
    <motion.div
      data-loan-list
      // No layout animation: the aside moves as a whole when the layout flips, and the headline above
      // glides its own height, so the list is carried along and never pulls against either.
      className="flex flex-col gap-3"
      initial="hidden"
      animate="visible"
      variants={swapInPlace}
    >
      <AnimatePresence initial={false}>
        {loans.map((loan, index) => (
          <RowSlot key={loan.id} loan={loan}>
            <LoanRow
              index={index}
              loan={loan}
              selected={loan.id === selectedId}
              detailed
              onEdit={() => void open(loan.id)}
            />
          </RowSlot>
        ))}
      </AnimatePresence>
      {loans.length < calculateRefinancingRequestLoansMax ? (
        <AddLoanButton disabled={adding} onClick={() => void open(crypto.randomUUID())} />
      ) : (
        <p className="text-small text-muted-foreground px-1 text-pretty">
          {m.onboarding_debt_limit_reached({ count: calculateRefinancingRequestLoansMax })}
        </p>
      )}
      <DebtTotal loans={loans} />
    </motion.div>
  )
}

/**
 * A row folds in and out of the list. Its gap to the next one sits inside, and the margins cancel
 * it while shut, so the list glides by whole rows. The inner box glides when the row's own height
 * changes, as it does when a loan is completed.
 */
function RowSlot({ loan, children }: { loan: Loan; children: ReactNode }) {
  const inner = useGlideHeight<HTMLDivElement>(String(isLoanComplete(loan)))
  return (
    <motion.div
      initial="hidden"
      animate="visible"
      exit="exit"
      variants={expand}
      // The bleed leaves room for the selected ring that overflow-hidden would clip.
      className="-m-1 -mb-4 overflow-hidden"
    >
      <div ref={inner} className="p-1 pb-4">
        {children}
      </div>
    </motion.div>
  )
}

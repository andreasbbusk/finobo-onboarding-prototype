import { calculateRefinancingRequestLoansMax } from '@finobo/api-contracts/generated/zod'
import { Button, swapInPlace } from '@finobo/ui'
import { Plus } from 'lucide-react'
import { AnimatePresence, motion } from 'motion/react'
import { type ReactNode, type Ref } from 'react'

import * as m from '~/paraglide/messages.js'

import { type Loan, type LoanKind, withKind } from '../../../lib/loans'
import { useOnboardingStore } from '../../../onboarding.store'
import { focusLoanRow } from './loan-focus'
import { LoanEditor } from './LoanEditor'
import { LoanRow } from './LoanRow'

export function LoanList({
  loans,
  editingId,
  openLoan,
  open,
  showAddLoan,
}: {
  loans: Loan[]
  editingId: string | null
  openLoan: Loan | null
  open: (id: string | null) => Promise<boolean>
  showAddLoan: boolean
}) {
  // popLayout lifts a leaving row or editor out of the flow, so the one taking its place
  // fades in where it stood. Nothing glides: a layout animation measures in page space, so
  // it would sweep everything below across the screen whenever the page also scrolls.
  return (
    <div data-loan-list className="relative flex flex-col gap-3">
      <AnimatePresence mode="popLayout" initial={false}>
        {loans.map((loan, index) =>
          loan.id === editingId ? (
            <ListItem key={`editor-${loan.id}`}>
              <DebtLoanEditor loan={loan} loans={loans} open={open} />
            </ListItem>
          ) : (
            <ListItem key={`row-${loan.id}`}>
              <LoanRow index={index} loan={loan} onEdit={() => void open(loan.id)} />
            </ListItem>
          ),
        )}
        {openLoan && !loans.includes(openLoan) && (
          <ListItem key={`editor-${openLoan.id}`}>
            <DebtLoanEditor loan={openLoan} loans={loans} open={open} />
          </ListItem>
        )}
        {showAddLoan && (
          <ListItem key="add">
            <AddLoanButton onClick={() => void open(crypto.randomUUID())} />
          </ListItem>
        )}
        {editingId === null && !showAddLoan && (
          <ListItem key="limit">
            <p className="text-small text-muted-foreground px-1 text-pretty">
              {m.onboarding_debt_limit_reached({ count: calculateRefinancingRequestLoansMax })}
            </p>
          </ListItem>
        )}
      </AnimatePresence>
    </div>
  )
}

// AnimatePresence's popLayout measures its children through this ref.
function ListItem({ children, ref }: { children: ReactNode; ref?: Ref<HTMLDivElement> }) {
  return (
    <motion.div ref={ref} initial="hidden" animate="visible" exit="exit" variants={swapInPlace}>
      {children}
    </motion.div>
  )
}

function AddLoanButton({ onClick }: { onClick: () => void }) {
  return (
    <Button data-add-loan variant="outline" size="lg" className="w-full" onClick={onClick}>
      <Plus size={18} strokeWidth={2} aria-hidden />
      {m.onboarding_debt_add()}
    </Button>
  )
}

/** The editor wired to the store. */
function DebtLoanEditor({
  loan,
  loans,
  open,
}: {
  loan: Loan
  loans: Loan[]
  open: (id: string | null) => Promise<boolean>
}) {
  const addLoan = useOnboardingStore((state) => state.addLoan)
  const patchLoan = useOnboardingStore((state) => state.patchLoan)
  const removeLoan = useOnboardingStore((state) => state.removeLoan)
  const isNew = !loans.includes(loan)
  const index = isNew ? loans.length : loans.indexOf(loan)
  const canRemove = !isNew && loans.length > 1

  function pickKind(kind: LoanKind) {
    if (isNew) {
      // The card is already open on this id, so storing the loan keeps the same editor.
      // A second click in the same moment must not store another loan.
      const stored = useOnboardingStore.getState().loans
      if (!stored.some((item) => item.id === loan.id)) addLoan({ ...loan, kind })
      return
    }
    patchLoan(loan.id, withKind(loan, kind))
  }

  function remove() {
    // canRemove keeps at least one other loan, so a neighbour is always there to take focus.
    const neighbour = loans[index + 1] ?? loans[index - 1]
    void open(null).then((closed) => {
      removeLoan(loan.id)
      // A tap during the fade opened another loan; focus stays with that one.
      if (closed && neighbour) focusLoanRow(neighbour.id)
    })
  }

  return (
    <LoanEditor
      index={index}
      loan={loan}
      loans={loans}
      onKind={pickKind}
      onChange={(patch) => patchLoan(loan.id, patch)}
      // Nothing to close to while no loan is stored, so the first blank card stays open.
      onCollapse={loans.length > 0 ? () => void open(null) : undefined}
      onRemove={canRemove ? remove : undefined}
      onSave={() => void open(null)}
    />
  )
}

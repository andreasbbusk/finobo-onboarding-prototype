import { calculateRefinancingRequestLoansMax } from '@finobo/api-contracts/generated/zod'
import { Button, swapInPlace } from '@finobo/ui'
import { Plus } from 'lucide-react'
import { AnimatePresence, motion } from 'motion/react'
import { type ReactNode, type Ref } from 'react'

import * as m from '~/paraglide/messages.js'

import { type Loan, type LoanKind, withKind } from '../../../lib/loans'
import { useGlideHeight } from '../../../hooks/use-glide-height'
import { useOnboardingStore } from '../../../onboarding.store'
import { focusLoanRow } from './loan-focus'
import { LoanEditor } from './LoanEditor'
import { LoanRow } from './LoanRow'

export function LoanList({
  desktop = false,
  loans,
  editingId,
  openLoan,
  open,
  showAddLoan,
  limitReached,
}: {
  /** From lg: a loan saves as it is typed, and a finished row shows only its balance. */
  desktop?: boolean
  loans: Loan[]
  editingId: string | null
  openLoan: Loan | null
  open: (id: string | null) => Promise<boolean>
  showAddLoan: boolean
  limitReached: boolean
}) {
  // popLayout lifts a leaving row or editor out of the flow, so the one taking its place
  // fades in where it stood. Nothing glides: a layout animation measures in page space, so
  // it would sweep everything below across the screen whenever the page also scrolls.
  return (
    <div data-loan-list className="relative flex flex-col gap-3">
      <AnimatePresence mode="popLayout" initial={false}>
        {[...loans, ...(openLoan && !loans.includes(openLoan) ? [openLoan] : [])].map(
          (loan, index) => (
            // Keyed by the loan alone, so a new loan keeps its card once it is stored.
            <ListItem key={loan.id}>
              <LoanSlot open={loan.id === editingId} desktop={desktop}>
                {loan.id === editingId ? (
                  <ListItem key="editor">
                    <DebtLoanEditor loan={loan} loans={loans} open={open} beside={desktop} />
                  </ListItem>
                ) : (
                  <ListItem key="row">
                    <LoanRow
                      index={index}
                      loan={loan}
                      detailed={desktop}
                      onEdit={() => void open(loan.id)}
                    />
                  </ListItem>
                )}
              </LoanSlot>
            </ListItem>
          ),
        )}
        {showAddLoan && (
          <ListItem key="add">
            <AddLoanButton onClick={() => void open(crypto.randomUUID())} />
          </ListItem>
        )}
        {limitReached && (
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

/**
 * One loan's place in the list. Row and editor cross-fade while the slot glides between their
 * heights, so opening and closing is one movement and what sits below follows it.
 */
function LoanSlot({
  open,
  desktop,
  children,
}: {
  open: boolean
  desktop: boolean
  children: ReactNode
}) {
  // Phone matches the original list: the row and editor cross-fade, and the card does not squash.
  const ref = useGlideHeight<HTMLDivElement>(desktop ? (open ? 'editor' : 'row') : null)
  return (
    <div ref={ref} className="relative">
      <AnimatePresence mode="popLayout" initial={false}>
        {children}
      </AnimatePresence>
    </div>
  )
}

// AnimatePresence's popLayout measures its children through this ref.
export function ListItem({ children, ref }: { children: ReactNode; ref?: Ref<HTMLDivElement> }) {
  return (
    <motion.div ref={ref} initial="hidden" animate="visible" exit="exit" variants={swapInPlace}>
      {children}
    </motion.div>
  )
}

export function AddLoanButton({ onClick, disabled }: { onClick: () => void; disabled?: boolean }) {
  return (
    <Button
      data-add-loan
      variant="outline"
      size="lg"
      className="w-full"
      disabled={disabled}
      onClick={onClick}
    >
      <Plus size={18} strokeWidth={2} aria-hidden />
      {m.onboarding_debt_add()}
    </Button>
  )
}

/** The editor wired to the store. With `beside` (desktop) it saves as it is typed: "Luk" or "Næste lån" moves on. */
export function DebtLoanEditor({
  loan,
  loans,
  open,
  beside = false,
}: {
  loan: Loan
  loans: Loan[]
  open: (id: string | null) => Promise<boolean>
  beside?: boolean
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
      beside={beside}
      onKind={pickKind}
      onChange={(patch) => patchLoan(loan.id, patch)}
      // Nothing to close to while no loan is stored, so the first blank card stays open.
      onCollapse={loans.length > 0 ? () => void open(null) : undefined}
      onRemove={canRemove ? remove : undefined}
      onSave={() => void open(null)}
    />
  )
}

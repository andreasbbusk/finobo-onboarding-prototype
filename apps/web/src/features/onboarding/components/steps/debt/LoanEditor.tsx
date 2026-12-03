import { Button, ChoiceChips, expand } from '@finobo/ui'
import { ChevronUp } from 'lucide-react'
import { AnimatePresence, motion } from 'motion/react'
import { type ReactNode, useLayoutEffect, useState } from 'react'

import * as m from '~/paraglide/messages.js'

import { isKindFull, type Loan, LOAN_KINDS, type LoanKind } from '../../../lib/loans'
import { KIND_TILES } from './loan-copy'
import { FLAG_MISSING } from './loan-focus'
import { LoanFields } from './LoanFields'
import { RemoveLoan } from './RemoveLoan'

interface LoanEditorProps {
  index: number
  loan: Loan
  loans: readonly Loan[]
  /** Beside the list, from lg: a loan has no save button of its own. */
  beside?: boolean
  onKind: (kind: LoanKind) => void
  onChange: (patch: Partial<Loan>) => void
  /** Closes the editor and keeps the loan as it is. Left out while no loan is stored. */
  onCollapse?: () => void
  /** Left out for the only loan, and for a loan not stored yet, which collapsing discards. */
  onRemove?: () => void
  /** Confirms this loan and closes the editor. Called only once the loan is complete. */
  onSave: () => void
}

export function LoanEditor({
  index,
  loan,
  loans,
  beside,
  onKind,
  onChange,
  onCollapse,
  onRemove,
  onSave,
}: LoanEditorProps) {
  return (
    <section data-open-loan={loan.id} className="bg-card flex flex-col gap-5 rounded-2xl p-6">
      <EditorHeading number={index + 1} onCollapse={onCollapse} />
      <KindTiles index={index} loan={loan} loans={loans} onKind={onKind} />
      <AnimatePresence initial={false}>
        {loan.kind && (
          // One reveal for every kind, so switching kind swaps the fields in place instead of
          // folding one set shut while the next grows open.
          <Reveal key="fields">
            {/* Keyed by kind: another kind is another loan, so its save warnings start over. */}
            <LoanFields
              key={loan.kind}
              kind={loan.kind}
              beside={beside}
              index={index}
              loan={loan}
              loans={loans}
              onChange={onChange}
              onSave={onSave}
            />
            {onRemove && <RemoveLoan number={index + 1} onRemove={onRemove} />}
          </Reveal>
        )}
      </AnimatePresence>
    </section>
  )
}

/**
 * Grows open inside the card. The negative top margin cancels the card's gap-5 while closed,
 * pt-6 sets the gap to the tiles once open, and the 4px side and bottom bleed leaves room
 * for focus rings that overflow-hidden would clip.
 */
function Reveal({ children }: { children: ReactNode }) {
  return (
    <motion.div
      className="-mx-1 -mt-5 -mb-1 overflow-hidden"
      initial="hidden"
      animate="visible"
      exit="exit"
      variants={expand}
    >
      <div className="flex flex-col gap-5 px-1 pt-6 pb-1">{children}</div>
    </motion.div>
  )
}

function EditorHeading({ number, onCollapse }: { number: number; onCollapse?: () => void }) {
  return (
    // min-h-touch holds the close button's height before it appears, so the first type pick does not push the card down.
    <div className="min-h-touch flex items-center justify-between gap-3">
      <h3 className="font-heading text-h5 text-foreground font-bold">
        {m.onboarding_debt_loan_title({ number })}
      </h3>
      {onCollapse && (
        <Button
          variant="link"
          onClick={onCollapse}
          aria-label={m.onboarding_debt_collapse_label({ number })}
          className="shrink-0"
        >
          {m.onboarding_debt_collapse()}
          <ChevronUp size={18} strokeWidth={2} aria-hidden />
        </Button>
      )}
    </div>
  )
}

type PartProps = Pick<LoanEditorProps, 'index' | 'loan' | 'loans'>

function KindTiles({ index, loan, loans, onKind }: PartProps & Pick<LoanEditorProps, 'onKind'>) {
  const [missingKind, setMissingKind] = useState(false)
  // Layout, not passive: continue flags in the same commit the card opens, before a passive effect runs.
  useLayoutEffect(() => {
    const onFlag = () => setMissingKind(loan.kind === null)
    document.addEventListener(FLAG_MISSING, onFlag)
    return () => document.removeEventListener(FLAG_MISSING, onFlag)
  }, [loan.kind])
  const options = LOAN_KINDS.map((value) => {
    const { label, Icon } = KIND_TILES[value]
    const icon = <Icon size={22} strokeWidth={1.75} aria-hidden />
    return {
      value,
      label: label(),
      icon,
      disabled: isKindFull(value, loans, index),
    }
  })

  return (
    <ChoiceChips
      label={m.onboarding_debt_kind_label()}
      error={missingKind && loan.kind === null ? m.onboarding_debt_missing_kind() : undefined}
      variant="tiles"
      options={options}
      value={loan.kind}
      onChange={onKind}
    />
  )
}

import { calculateRefinancingRequestLoansMax } from '@finobo/api-contracts/generated/zod'
import { Button, cn, softExit } from '@finobo/ui'
import { animate } from 'motion/react'
import { useEffect, useRef, useState } from 'react'
import { flushSync } from 'react-dom'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import {
  BLANK_LOAN,
  debtTotal,
  hasDraftElsewhere,
  isDebtStepComplete,
  isLoanComplete,
  isOffRegister,
  isUnconfirmedRegistered,
  type Loan,
} from '../../../lib/loans'
import { kroner } from '../../../lib/result-copy'
import { useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingAdvisor, useOnboardingShell } from '../../shell/onboarding-shell-context'
import { StepFooter } from '../../shell/StepFooter'
import { loanName } from './loan-copy'
import { focusLoanRow } from './loan-focus'
import { LoanList } from './LoanList'

export function DebtStep() {
  useKeyboardInset()
  const loans = useOnboardingStore((state) => state.loans)
  const { editing, open } = useLoanEditor(loans)
  // A loan not stored yet has its id only here, until its first kind click stores it.
  const openLoan =
    editing === null
      ? null
      : (loans.find((loan) => loan.id === editing) ?? { ...BLANK_LOAN, id: editing })
  const { goNext } = useOnboardingShell()
  const [advisor, advisorKey] = advisorFor(loans, openLoan)
  useOnboardingAdvisor(advisor, advisorKey)

  return (
    <div className="flex flex-1 flex-col gap-3 pb-[var(--keyboard-inset,0px)]">
      <LoanList
        loans={loans}
        editingId={editing}
        openLoan={openLoan}
        open={open}
        showAddLoan={editing === null && loans.length < calculateRefinancingRequestLoansMax}
      />
      <DebtTotal loans={loans} />
      <DebtFooter
        goNext={goNext}
        status={overviewStatus(loans)}
        canContinue={isDebtStepComplete(loans)}
      />
    </div>
  )
}

function useLoanEditor(loans: readonly Loan[]) {
  const [editing, setEditing] = useState<string | null>(() =>
    loans.length === 0 ? crypto.randomUUID() : (loans.find(isUnconfirmedRegistered)?.id ?? null),
  )

  // Taps during the close fade open another loan; the stale close must not shut it.
  const latest = useRef(editing)
  // A second close tap waits on the first, so the fade runs out and a remove follows it.
  const closing = useRef<Promise<boolean>>(Promise.resolve(true))

  /** Resolves true when it leaves the list closed, false when a tap opened another loan first. */
  function open(id: string | null) {
    if (id === null && latest.current === null) return closing.current
    const swap = swapEditor(id)
    if (id === null) closing.current = swap
    return swap
  }

  async function swapEditor(id: string | null): Promise<boolean> {
    const closed = latest.current
    latest.current = id
    if (id === null) {
      if (closed) await fadeOutEditor(closed)
      if (latest.current !== null) return false
      jumpToList()
    }
    // Commit before scroll or delete, so this click paints the loan it just chose.
    flushSync(() => setEditing(id))
    if (id === null) {
      if (closed) focusLoanRow(closed)
      return true
    }
    document
      .querySelector(`[data-open-loan="${id}"]`)
      ?.scrollIntoView({ block: 'nearest', behavior: prefersReducedMotion() ? 'auto' : 'smooth' })
    return false
  }

  return { editing, open }
}

function prefersReducedMotion() {
  return window.matchMedia('(prefers-reduced-motion: reduce)').matches
}

async function fadeOutEditor(id: string) {
  const editor = document.querySelector(`[data-open-loan="${id}"]`)
  if (editor) await animate(editor, { opacity: 0 }, softExit)
}

/**
 * Called while nothing is on show, so the swap that follows happens in place and closing never
 * waits on a scroll: a smooth scroll's length is the browser's to choose, and any swap timed
 * against it either starts late or lands while the page is still moving.
 */
function jumpToList() {
  const list = document.querySelector('[data-loan-list]')
  if (!list) return
  const offset = parseFloat(getComputedStyle(document.documentElement).scrollPaddingTop) || 0
  const gap = list.getBoundingClientRect().top - offset
  if (gap < 0) window.scrollBy({ top: gap, behavior: 'instant' })
}

function advisorFor(loans: readonly Loan[], openLoan: Loan | null) {
  const editingLoan = openLoan !== null
  if (openLoan && isLoanComplete(openLoan)) {
    return [m.onboarding_advisor_debt_ready(), 'debt-ready'] as const
  }
  if (openLoan?.registerEntry && isOffRegister(openLoan)) {
    const kind = loanName({ ...openLoan, kind: openLoan.registerEntry.kind })
    return [m.onboarding_advisor_debt_off_register({ kind }), 'debt-off-register'] as const
  }
  if (openLoan && hasDraftElsewhere(openLoan)) {
    return [m.onboarding_advisor_debt_draft_kept(), 'debt-draft-kept'] as const
  }
  const unfinished = loans.some((loan) => !isLoanComplete(loan))
  if (loans.some(isUnconfirmedRegistered)) {
    return [m.onboarding_advisor_debt_registered(), 'debt-registered'] as const
  }
  if (!editingLoan && unfinished) return [m.onboarding_advisor_debt_open(), 'debt-open'] as const
  if (!editingLoan && loans.some(isLoanComplete)) {
    return [m.onboarding_advisor_debt_saved(), 'debt-saved'] as const
  }
  if (editingLoan && loans.some(isLoanComplete)) {
    return [m.onboarding_advisor_debt_next(), 'debt-next'] as const
  }
  return [m.onboarding_advisor_debt_start(), 'debt-start'] as const
}

/** What keeps continue from opening. Nothing once the step can be left. */
function overviewStatus(loans: readonly Loan[]) {
  if (isDebtStepComplete(loans)) return null
  if (loans.some((loan) => !isLoanComplete(loan))) return m.onboarding_debt_finish_first()
  return loans.length > 0 ? m.onboarding_debt_home_first() : null
}

/** Back and continue move between the steps. Saving a loan is the editor's own button. */
function DebtFooter({
  goNext,
  status,
  canContinue,
}: {
  goNext?: () => void
  /** Why continue is or is not available, shown above the buttons. */
  status: string | null
  canContinue: boolean
}) {
  const canLeave = canContinue && goNext !== undefined
  return (
    <div className="mt-auto flex flex-col gap-3 pt-4">
      {/* Always mounted: a live region added together with its text is often not read out. */}
      <p role="status" className="text-small text-foreground text-pretty empty:hidden">
        {status}
      </p>
      <StepFooter>
        <Button type="button" size="lg" className="w-full" disabled={!canLeave} onClick={goNext}>
          {m.onboarding_debt_continue()}
        </Button>
      </StepFooter>
    </div>
  )
}

/** The keypad covers the bottom of the page. The toolbar changes the same viewport, so pad only while a field is focused. */
function useKeyboardInset() {
  useEffect(() => {
    const viewport = window.visualViewport
    if (!viewport) return
    const root = document.documentElement
    const apply = () => {
      const editing =
        document.activeElement instanceof Element &&
        document.activeElement.matches('input, textarea')
      const covered = editing ? window.innerHeight - viewport.height - viewport.offsetTop : 0
      if (covered > 0) root.style.setProperty('--keyboard-inset', `${covered}px`)
      else root.style.removeProperty('--keyboard-inset')
    }
    apply()
    viewport.addEventListener('resize', apply)
    viewport.addEventListener('scroll', apply)
    document.addEventListener('focusin', apply)
    document.addEventListener('focusout', apply)
    return () => {
      viewport.removeEventListener('resize', apply)
      viewport.removeEventListener('scroll', apply)
      document.removeEventListener('focusin', apply)
      document.removeEventListener('focusout', apply)
      root.style.removeProperty('--keyboard-inset')
    }
  }, [])
}

function DebtTotal({ loans }: { loans: readonly Loan[] }) {
  const { count, sum } = debtTotal(loans)
  // Holds its place while empty, so the first debt typed fades the line in without moving the footer.
  return (
    <div
      aria-hidden={count === 0}
      className={cn(
        'flex items-baseline justify-between gap-3 px-1 transition-opacity duration-200 ease-out',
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

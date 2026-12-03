import { calculateRefinancingRequestLoansMax } from '@finobo/api-contracts/generated/zod'
import { Button, softExit } from '@finobo/ui'
import { animate } from 'motion/react'
import { useEffect, useRef, useState } from 'react'
import { flushSync } from 'react-dom'

import { useIsDesktop } from '~/hooks/use-is-desktop'
import * as m from '~/paraglide/messages.js'

import { prefersReducedMotion } from '../../../lib/fade'
import { glideToTop } from '../../../lib/glide-to-top'
import {
  BLANK_LOAN,
  isDebtStepComplete,
  isEmptyLoan,
  isLoanComplete,
  isUnconfirmedRegistered,
  type Loan,
} from '../../../lib/loans'
import { useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingAdvisor, useOnboardingShell } from '../../shell/onboarding-shell-context'
import { StepFooter } from '../../shell/StepFooter'
import { DebtTotal } from './DebtTotal'
import { debtAdvisor } from './debt-advisor'
import { FLAG_MISSING, focusLoan, focusLoanRow } from './loan-focus'
import { AddLoanButton, LoanList } from './LoanList'

export function DebtStep() {
  useKeyboardInset()
  const desktop = useIsDesktop()
  const loans = useOnboardingStore((state) => state.loans)
  const { editing, open } = useLoanEditor(loans, desktop)
  // A loan not stored yet has its id only here, until its first kind click stores it.
  const openLoan =
    editing === null
      ? null
      : (loans.find((loan) => loan.id === editing) ?? { ...BLANK_LOAN, id: editing })
  const { goNext } = useOnboardingShell()
  const [advisor, advisorKey] = debtAdvisor(loans, openLoan, desktop)
  // From lg the step keeps the one centred column every other step has.
  useOnboardingAdvisor(advisor, advisorKey, { split: !desktop && openLoan !== null })
  // A blocked continue still answers: it takes the user to what is missing.
  function showWhatIsMissing() {
    const stored = openLoan && loans.find((loan) => loan.id === openLoan.id)
    const target =
      (stored && !isLoanComplete(stored) ? stored : undefined) ??
      loans.find((loan) => !isLoanComplete(loan))
    if (target) {
      if (editing === target.id) flagMissing()
      else void open(target.id).then(flagMissing)
      return
    }
    // No loan is stored yet. The open card asks for a type; with no card, one opens and asks.
    if (!openLoan) {
      void open(crypto.randomUUID()).then(flagMissing)
      return
    }
    flagMissing()
    focusLoan(openLoan.id)
  }
  const nextLoan =
    desktop && openLoan && isLoanComplete(openLoan)
      ? loans.find((loan) => !isLoanComplete(loan))
      : undefined

  function continueStep() {
    if (nextLoan) return void open(nextLoan.id)
    if (isDebtStepComplete(loans)) return goNext?.()
    showWhatIsMissing()
  }

  const canAddLoan =
    (editing === null || (desktop && openLoan !== null && isLoanComplete(openLoan))) &&
    loans.length < calculateRefinancingRequestLoansMax

  const footer = (
    <div className="mt-auto pt-4 lg:contents">
      <StepFooter
        secondary={
          canAddLoan ? <AddLoanButton onClick={() => void open(crypto.randomUUID())} /> : null
        }
      >
        <Button
          type="button"
          size="lg"
          className="w-full"
          disabled={!goNext}
          onClick={continueStep}
        >
          {nextLoan ? m.onboarding_debt_next_loan() : m.onboarding_debt_continue()}
        </Button>
      </StepFooter>
    </div>
  )

  return (
    <div className="flex flex-1 flex-col gap-3 pb-[var(--keyboard-inset,0px)]">
      <LoanList
        desktop={desktop}
        loans={loans}
        editingId={editing}
        openLoan={openLoan}
        open={open}
        // On desktop adding a loan is a footer action, and a finished loan saves as it is typed, so it does not wait for a close.
        showAddLoan={!desktop && canAddLoan}
        limitReached={editing === null && loans.length >= calculateRefinancingRequestLoansMax}
      />
      <DebtTotal loans={loans} />
      {footer}
    </div>
  )
}

function useLoanEditor(loans: readonly Loan[], desktop: boolean) {
  const [editing, setEditing] = useState<string | null>(() => initialEditing(loans, desktop))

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
      // Desktop cross-fades the editor into its row in one glide (LoanSlot); mobile folds it away first.
      if (closed && !desktop) await fadeOutEditor(closed)
      if (latest.current !== null) return false
      // On desktop the closed list fits the screen, so it glides back up to Anne instead of leaving a gap.
      if (desktop) void glideUpUnderFooter()
      else jumpToList()
    }
    // Commit before scroll or delete, so this click paints the loan it just chose.
    flushSync(() => setEditing(id))
    // Moving on to another loan drops one left with a kind and nothing typed.
    // Closing keeps it: the only loan would otherwise vanish, and continue would have nothing to point at.
    if (desktop && id !== null && closed && closed !== id) discardIfEmpty(closed)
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

/**
 * Scrolls to the top while the closing card shrinks. The sticky actions bar ends with the step's
 * column, so a column shorter than the scroll would lift the bar mid-screen until the scroll caught up;
 * the column holds the screen's height below the scroll until the glide is done.
 */
async function glideUpUnderFooter() {
  const column = document.querySelector('[data-step-actions]')?.parentElement
  if (!column) return glideToTop()
  const hold = () => (column.style.minHeight = `${window.scrollY + window.innerHeight}px`)
  hold()
  window.addEventListener('scroll', hold, { passive: true })
  await glideToTop()
  window.removeEventListener('scroll', hold)
  column.style.minHeight = ''
}

// Fades and folds shut, so what sits under the editor slides up instead of jumping when it goes.
async function fadeOutEditor(id: string) {
  const editor = document.querySelector<HTMLElement>(`[data-open-loan="${id}"]`)
  if (!editor) return
  // Reduced motion keeps the fade and drops the movement.
  if (prefersReducedMotion()) return void (await animate(editor, { opacity: 0 }, softExit))
  editor.style.overflow = 'hidden'
  await animate(editor, { opacity: 0, height: 0 }, softExit)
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

/**
 * What is open on arrival. A desktop opens the first loan to fill in, so the one job on the page is
 * already in front of the user. A phone starts on the list unless a register loan needs checking.
 */
function initialEditing(loans: readonly Loan[], desktop: boolean) {
  if (loans.length === 0) return crypto.randomUUID()
  if (desktop) return loans.find((loan) => !isLoanComplete(loan))?.id ?? null
  return loans.find(isUnconfirmedRegistered)?.id ?? null
}

/** A loan left with a kind picked and nothing typed, while another is opened, was a mis-click. */
function discardIfEmpty(id: string) {
  const { loans, removeLoan } = useOnboardingStore.getState()
  const loan = loans.find((item) => item.id === id)
  if (loan && isEmptyLoan(loan)) removeLoan(id)
}

function flagMissing() {
  requestAnimationFrame(() => document.dispatchEvent(new Event(FLAG_MISSING)))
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

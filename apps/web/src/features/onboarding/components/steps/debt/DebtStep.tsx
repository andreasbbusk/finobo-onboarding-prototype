import { calculateRefinancingRequestLoansMax } from '@finobo/api-contracts/generated/zod'
import { Button, easeOutStrong, softExit } from '@finobo/ui'
import { AnimatePresence, animate } from 'motion/react'
import { useEffect, useRef, useState } from 'react'
import { createPortal, flushSync } from 'react-dom'

import { useIsDesktop } from '~/hooks/use-is-desktop'
import * as m from '~/paraglide/messages.js'

import { useGlideHeight } from '../../../hooks/use-glide-height'
import { fadeBack, fadeOut, glideFrom, placesOf, prefersReducedMotion } from '../../../lib/fade'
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
import { DesktopLoans } from './DesktopLoans'
import { debtAdvisor } from './debt-advisor'
import { FLAG_MISSING, focusLoan, focusLoanRow } from './loan-focus'
import { DebtLoanEditor, ListItem, LoanList } from './LoanList'

export function DebtStep() {
  useKeyboardInset()
  const desktop = useIsDesktop()
  const loans = useOnboardingStore((state) => state.loans)
  const { editing, open } = useLoanEditor(loans, desktop)
  const stage = useGlideHeight<HTMLDivElement>(editing)
  // A loan not stored yet has its id only here, until its first kind click stores it.
  const openLoan =
    editing === null
      ? null
      : (loans.find((loan) => loan.id === editing) ?? { ...BLANK_LOAN, id: editing })
  const { goNext, asideSlot } = useOnboardingShell()
  const [advisor, advisorKey] = debtAdvisor(loans, openLoan, desktop)
  // Two columns while a loan is open; with none open the list has nothing beside it, so it is the centred column.
  useOnboardingAdvisor(advisor, advisorKey, { split: openLoan !== null })
  // Beside the list a blocked continue still answers: it takes the user to what is missing.
  function showWhatIsMissing() {
    const stored = openLoan && loans.find((loan) => loan.id === openLoan.id)
    const target =
      (stored && !isLoanComplete(stored) ? stored : undefined) ??
      loans.find((loan) => !isLoanComplete(loan))
    if (target) {
      const flag = () =>
        requestAnimationFrame(() => document.dispatchEvent(new Event(FLAG_MISSING)))
      if (editing === target.id) flag()
      else void open(target.id).then(flag)
    } else if (openLoan) focusLoan(openLoan.id)
    else void open(crypto.randomUUID())
  }
  const footer = (
    <DebtFooter
      goNext={goNext}
      status={overviewStatus(loans, desktop)}
      canContinue={isDebtStepComplete(loans)}
      onBlocked={desktop ? showWhatIsMissing : undefined}
    />
  )

  if (desktop) {
    return (
      <div className="relative flex flex-1 flex-col gap-3">
        {asideSlot && loans.length > 0
          ? createPortal(
              <DesktopLoans
                loans={loans}
                selectedId={editing}
                adding={openLoan !== null && !loans.some((loan) => loan.id === openLoan.id)}
                open={open}
              />,
              asideSlot,
            )
          : null}
        {/* The editor changes height with the loan, so the swap fades like the phone's and the box glides to the new height. */}
        {/* Keyed, so closing drops the editor at once: it would fade out as a ghost over the new layout. */}
        <div ref={stage}>
          <AnimatePresence key={openLoan ? 'open' : 'closed'} mode="popLayout">
            {openLoan && (
              <ListItem key={openLoan.id}>
                <DebtLoanEditor loan={openLoan} loans={loans} open={open} beside />
              </ListItem>
            )}
          </AnimatePresence>
        </div>
        {footer}
      </div>
    )
  }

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
    // Beside the list nothing folds shut, so a pick only moves the editor. Saving moves on to the
    // next loan that still needs filling in, and closes when none does.
    if (desktop) return swapBeside(id)
    if (id === null && latest.current === null) return closing.current
    const swap = swapEditor(id)
    if (id === null) closing.current = swap
    return swap
  }

  /** Out, then in: the editor and Anne's message fade out, the swap commits, and the new ones fade in. */
  async function swapBeside(id: string | null): Promise<boolean> {
    const closed = latest.current
    // Beside the list nothing closes: there is no save to close on, and the list on the left is the overview.
    if (id === null || id === closed) return false
    const target = id
    latest.current = target
    // Opening from the centred list commits at once, so a tap never waits: the layout glides itself.
    const flips = (target === null) !== (closed === null)
    const dimmed = closed ? await dim(messageChanges(loans, closed, target)) : []
    // A later tap took over while this one faded out; it commits for itself.
    if (latest.current !== target) return false
    // Everything that changes place when the layout flips between split and column glides there.
    const places = placesOf(footers())
    const backBefore = backLink()?.getBoundingClientRect()
    flushSync(() => setEditing(target))
    // Back is a different element in each layout, so the new one starts where the old one stood.
    const back = backLink()
    glideFrom(flips && back && backBefore ? [...places, [back, backBefore]] : places)
    // The old editor is still mounted until its exit ends; lighting it would show it beside the new one.
    fadeBack(dimmed.filter((part) => !part.hasAttribute('data-open-loan')))
    focusLoan(target)
    if (closed) discardIfEmpty(closed)
    return false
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

/** The back link in view: the left column's in two columns, the footer's in one. */
function backLink() {
  return (
    [...document.querySelectorAll('button')].find(
      (button) =>
        button.textContent?.trim() === m.onboarding_back() && button.offsetParent !== null,
    ) ?? null
  )
}

/** What changes place when the layout flips: the left column, the step's own buttons and the page footer. */
function footers() {
  return [
    document.querySelector('[data-aside]'),
    // Each by itself: the status line hugs the left edge and the button the right, and the column's width changes.
    document.querySelector('[data-debt-footer] [role=status]'),
    document.querySelector('[data-debt-footer] [data-continue]'),
    document.querySelector('footer'),
  ].filter((part) => part !== null)
}

/** Anne's message only leaves when the next state says something else; the same words stay put. */
function messageChanges(loans: readonly Loan[], from: string, to: string | null) {
  const openLoan = (id: string | null) =>
    id === null ? null : (loans.find((loan) => loan.id === id) ?? { ...BLANK_LOAN, id })
  return debtAdvisor(loans, openLoan(from), true)[0] !== debtAdvisor(loans, openLoan(to), true)[0]
}

/** The open editor and, when it changes, Anne's message fade out together, so a swap reads as out, then in. */
async function dim(fadeMessage: boolean) {
  const parts = [
    document.querySelector('[data-open-loan]'),
    fadeMessage ? document.querySelector('[data-advisor-message]') : null,
  ].filter((part) => part !== null)
  await fadeOut(parts)
  return parts
}

// Fades and folds shut, so what sits under the editor slides up instead of jumping when it goes.
async function fadeOutEditor(id: string) {
  const editor = document.querySelector<HTMLElement>(`[data-open-loan="${id}"]`)
  if (!editor) return
  // Reduced motion keeps the fade and drops the movement.
  if (prefersReducedMotion()) return void (await animate(editor, { opacity: 0 }, softExit))
  editor.style.overflow = 'hidden'
  const shut = { opacity: 0, height: 0, paddingTop: 0, paddingBottom: 0 }
  await animate(editor, shut, { duration: 0.2, ease: easeOutStrong })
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
 * What is open on arrival. Beside the list a loan always is, so the layout does not depend on how the
 * user got here: the one to fill in, or the first. A phone starts on the list unless a register loan needs checking.
 */
function initialEditing(loans: readonly Loan[], desktop: boolean) {
  if (loans.length === 0) return crypto.randomUUID()
  const unfinished = desktop ? loans.find((loan) => !isLoanComplete(loan)) : undefined
  return (
    (loans.find(isUnconfirmedRegistered) ?? unfinished ?? (desktop ? loans[0] : undefined))?.id ??
    null
  )
}

/** A loan left with a kind picked and nothing typed was a mis-click: it goes, instead of blocking continue. */
function discardIfEmpty(id: string) {
  const { loans, removeLoan } = useOnboardingStore.getState()
  const loan = loans.find((item) => item.id === id)
  if (loan && isEmptyLoan(loan)) removeLoan(id)
}

/** What keeps continue from opening. Nothing once the step can be left. Beside the list it names the loan. */
function overviewStatus(loans: readonly Loan[], beside: boolean) {
  if (isDebtStepComplete(loans)) return null
  const unfinished = loans.findIndex((loan) => !isLoanComplete(loan))
  if (unfinished >= 0) {
    return beside
      ? m.onboarding_debt_finish_loan({ number: unfinished + 1 })
      : m.onboarding_debt_finish_first()
  }
  return loans.length > 0 ? m.onboarding_debt_home_first() : null
}

/** Back and continue move between the steps. Saving a loan is the editor's own button. */
function DebtFooter({
  goNext,
  status,
  canContinue,
  onBlocked,
}: {
  goNext?: () => void
  /** Why continue is or is not available, shown above the buttons. */
  status: string | null
  canContinue: boolean
  /** Left out on a phone, where continue stays disabled. Given, a blocked continue runs it instead. */
  onBlocked?: () => void
}) {
  const canLeave = canContinue && goNext !== undefined
  return (
    <div
      data-debt-footer
      className="mt-auto flex flex-col gap-3 pt-4 lg:mt-2 lg:pt-2 lg:in-data-[layout=split]:mt-auto"
    >
      {/* Always mounted: a live region added together with its text is often not read out. */}
      <p role="status" className="text-small text-foreground text-pretty empty:hidden">
        {status}
      </p>
      <StepFooter>
        <Button
          data-continue
          type="button"
          size="lg"
          className="w-full"
          disabled={onBlocked ? goNext === undefined : !canLeave}
          onClick={canLeave ? goNext : onBlocked}
        >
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

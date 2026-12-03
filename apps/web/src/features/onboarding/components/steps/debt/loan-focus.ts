import type { LoanField } from '../../../lib/loans'
import { prefersReducedMotion } from '../../../lib/fade'

export function scrollToLoanField(field: LoanField) {
  const target = document.querySelector(`[data-open-loan] [data-loan-field="${field}"]`)
  const reduce = prefersReducedMotion()
  target?.scrollIntoView({ block: 'start', behavior: reduce ? 'auto' : 'smooth' })
  return target
}

/** The closed loan's row takes focus, or add loan when the loan was never stored. */
export function focusLoanRow(id: string) {
  const list = document.querySelector('[data-loan-list]')
  const target =
    list?.querySelector<HTMLElement>(`[data-loan-row="${id}"]`) ??
    list?.querySelector<HTMLElement>('[data-add-loan]')
  target?.focus({ preventScroll: true })
}

/** Brings the field below the header with its label in view, then puts the cursor in it. */
export function goToField(field: LoanField) {
  scrollToLoanField(field)
    ?.querySelector<HTMLElement>('input, [role="radio"]:not([data-disabled])')
    ?.focus({ preventScroll: true })
}

/**
 * The open loan takes the cursor: its first empty field, or its kind while it has none or is complete.
 * Beside the list the editor is not under the pointer's last click, so a keyboard would otherwise
 * tab through every row to reach it.
 */
export function focusLoan(id: string) {
  const editor = document.querySelector(`[data-open-loan="${id}"]`)
  const field = editor?.querySelector('[data-empty]') ?? editor
  const target = field?.querySelector<HTMLElement>(
    '[data-loan-review-heading], [role="radio"][aria-checked="true"]:not([aria-hidden]), input:not([aria-hidden]), [role="radio"]:not([aria-hidden], [data-disabled])',
  )
  target?.focus()
}

/** Fired on the document: every empty field of the open loan shows what it needs. */
export const FLAG_MISSING = 'loan:flag-missing'

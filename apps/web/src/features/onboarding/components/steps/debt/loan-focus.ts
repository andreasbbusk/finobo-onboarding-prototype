import type { LoanField } from '../../../lib/loans'

export function scrollToLoanField(field: LoanField) {
  const target = document.querySelector(`[data-open-loan] [data-loan-field="${field}"]`)
  const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches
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

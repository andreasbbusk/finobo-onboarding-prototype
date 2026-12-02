import { calculateRefinancingRequestLoansMax } from '@finobo/api-contracts/generated/zod'

import * as m from '~/paraglide/messages.js'

import {
  isHomeLoan,
  isLoanComplete,
  isOffRegister,
  isUnconfirmedRegistered,
  type Loan,
} from '../../../lib/loans'
import { loanName } from './loan-copy'

/**
 * Anne's message for what is on screen: the open loan's editor, or the list when none is open.
 * The key changes with the message, so the step moves focus only when the words do.
 * `beside` is the desktop layout, where a loan has no save button: it is saved as it is typed,
 * and the footer's continue (or "Næste lån") is the next move.
 */
export function debtAdvisor(loans: readonly Loan[], openLoan: Loan | null, beside = false) {
  if (!openLoan) return listAdvisor(loans)
  return beside ? besideAdvisor(loans, openLoan) : editorAdvisor(loans, openLoan)
}

function editorAdvisor(loans: readonly Loan[], loan: Loan) {
  if (isLoanComplete(loan)) return [m.onboarding_advisor_debt_ready(), 'debt-ready'] as const
  const special = registerAdvisor(loan)
  if (special) return special
  // The other loans are the ones saved already: this one is not complete.
  if (loans.some(isLoanComplete)) {
    return loans.some(isHomeLoan)
      ? ([m.onboarding_advisor_debt_next(), 'debt-next'] as const)
      : ([m.onboarding_advisor_debt_next_home(), 'debt-next-home'] as const)
  }
  return [m.onboarding_advisor_debt_start(), 'debt-start'] as const
}

function besideAdvisor(loans: readonly Loan[], loan: Loan) {
  if (isLoanComplete(loan)) return readyAdvisor(loans, loan)
  const special = registerAdvisor(loan)
  if (special) return special
  const index = loans.findIndex((item) => item.id === loan.id)
  // Stored, and not the only loan: not a new one to add, so it says which one to fill in.
  if (index >= 0 && loans.length > 1) {
    const number = index + 1
    return [m.onboarding_advisor_debt_filling({ number }), `debt-filling-${number}`] as const
  }
  // Not stored yet: a blank card opened to add a loan beside the others.
  if (index < 0 && loans.length > 0) {
    return loans.some(isHomeLoan)
      ? ([m.onboarding_advisor_debt_next_beside(), 'debt-next-beside'] as const)
      : ([m.onboarding_advisor_debt_next_home(), 'debt-next-home'] as const)
  }
  return [m.onboarding_advisor_debt_start(), 'debt-start'] as const
}

/** A complete loan beside the list: what is left to do, since nothing is left to save. The list on the left is how to get there. */
function readyAdvisor(loans: readonly Loan[], loan: Loan) {
  const unfinished = loans.findIndex((item) => item.id !== loan.id && !isLoanComplete(item))
  if (unfinished >= 0) {
    const number = unfinished + 1
    return [m.onboarding_advisor_debt_ready_next({ number }), `debt-ready-next-${number}`] as const
  }
  if (!loans.some(isHomeLoan)) {
    return [m.onboarding_advisor_debt_ready_home(), 'debt-ready-home'] as const
  }
  if (loans.length >= calculateRefinancingRequestLoansMax) {
    return [m.onboarding_advisor_debt_full(), 'debt-full'] as const
  }
  return [m.onboarding_advisor_debt_ready_more(), 'debt-ready-more'] as const
}

/** What the land register says about the open loan, when that is what the user is looking at. */
function registerAdvisor(loan: Loan) {
  if (loan.registerEntry && isOffRegister(loan)) {
    const kind = loanName({ ...loan, kind: loan.registerEntry.kind })
    return [m.onboarding_advisor_debt_off_register({ kind }), 'debt-off-register'] as const
  }
  if (isUnconfirmedRegistered(loan)) {
    return [m.onboarding_advisor_debt_registered(), 'debt-registered'] as const
  }
  return null
}

function listAdvisor(loans: readonly Loan[]) {
  if (loans.some((loan) => !isLoanComplete(loan))) {
    return [m.onboarding_advisor_debt_open(), 'debt-open'] as const
  }
  if (loans.length === 0) return [m.onboarding_advisor_debt_start(), 'debt-start'] as const
  if (!loans.some(isHomeLoan)) return [m.onboarding_advisor_debt_home(), 'debt-home'] as const
  if (loans.length >= calculateRefinancingRequestLoansMax) {
    return [m.onboarding_advisor_debt_full(), 'debt-full'] as const
  }
  return [m.onboarding_advisor_debt_saved(), 'debt-saved'] as const
}

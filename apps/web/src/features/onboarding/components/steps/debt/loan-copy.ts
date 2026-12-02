import { CreditCard, House, Landmark, type LucideIcon } from 'lucide-react'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import {
  missingFields,
  loanCategory,
  LOAN_FIELDS,
  LOAN_NUMBER_RANGES,
  type Loan,
  type LoanField,
  type LoanKind,
} from '../../../lib/loans'

export const KIND_TILES: Record<LoanKind, { label: () => string; Icon: LucideIcon }> = {
  realkredit: { label: m.onboarding_debt_kind_realkredit, Icon: House },
  banklaan: { label: m.onboarding_debt_kind_banklaan, Icon: Landmark },
  other: { label: m.onboarding_debt_kind_other, Icon: CreditCard },
}

export type ChoiceField = 'rateType' | 'repayment' | 'otherCategory'

export const CHOICE_FIELDS = {
  rateType: {
    label: m.onboarding_debt_rate_type_label,
    missing: m.onboarding_debt_missing_rate_type,
    options: [
      ['fast', m.onboarding_debt_rate_type_fast],
      ['variabel', m.onboarding_debt_rate_type_variabel],
    ],
  },
  repayment: {
    label: m.onboarding_debt_repayment_label,
    missing: m.onboarding_debt_missing_repayment,
    options: [
      ['afdrag', m.onboarding_debt_repayment_afdrag],
      ['afdragsfri', m.onboarding_debt_repayment_afdragsfri],
    ],
  },
  otherCategory: {
    label: m.onboarding_debt_other_category_label,
    missing: m.onboarding_debt_missing_other_category,
    options: [
      ['car', m.onboarding_debt_other_car],
      ['consumer', m.onboarding_debt_other_consumer],
      ['student', m.onboarding_debt_other_student],
      ['family', m.onboarding_debt_other_family],
    ],
  },
} as const satisfies {
  [F in ChoiceField]: {
    label: () => string
    missing: () => string
    options: readonly (readonly [NonNullable<Loan[F]>, () => string])[]
  }
}

export type NumberField = Exclude<LoanField, ChoiceField>

type LoanFieldCopy = {
  label: () => string
  hint: () => string
  unit: () => string
  missing: () => string
}

/** A `LoanField` with no choice or number copy is `never`, so the object is missing a key. */
export const NUMBER_FIELDS: Record<NumberField, LoanFieldCopy> = {
  remainingDebt: {
    label: m.onboarding_debt_remaining_debt_label,
    hint: m.onboarding_debt_remaining_debt_hint,
    unit: m.onboarding_debt_unit_kroner,
    missing: m.onboarding_debt_missing_remaining_debt,
  },
  interestRate: {
    label: m.onboarding_debt_interest_rate_label,
    hint: m.onboarding_debt_interest_rate_hint,
    unit: m.onboarding_debt_unit_percent,
    missing: m.onboarding_debt_missing_interest_rate,
  },
  remainingTermYears: {
    label: m.onboarding_debt_term_label,
    hint: m.onboarding_debt_term_hint,
    unit: m.onboarding_debt_unit_years,
    missing: m.onboarding_debt_missing_term,
  },
  monthlyPayment: {
    label: m.onboarding_debt_monthly_payment_label,
    hint: m.onboarding_debt_monthly_payment_hint,
    unit: m.onboarding_debt_unit_monthly,
    missing: m.onboarding_debt_missing_monthly_payment,
  },
}

/**
 * A number's hint. Beside the list the hint of a figure the user may not know also says an estimate
 * is fine, so the doubt is answered where it arises. The bottom note carries that on a phone.
 */
export function fieldHint(field: NumberField, kind: LoanKind, beside: boolean) {
  if (beside && field === 'interestRate') {
    return kind === 'other'
      ? m.onboarding_debt_interest_rate_hint_other()
      : m.onboarding_debt_interest_rate_hint_estimate()
  }
  if (beside && field === 'remainingTermYears') return m.onboarding_debt_term_hint_estimate()
  return NUMBER_FIELDS[field].hint()
}

export const isChoiceField = (field: LoanField): field is ChoiceField => field in CHOICE_FIELDS
const isNumberField = (field: LoanField): field is NumberField => field in NUMBER_FIELDS

const LOAN_NAMES = {
  realkredit: m.onboarding_debt_name_realkredit,
  banklaan: m.onboarding_debt_name_banklaan,
  car: m.onboarding_debt_name_car,
  consumer: m.onboarding_debt_name_consumer,
  student: m.onboarding_debt_name_student,
  family: m.onboarding_debt_name_family,
  other: m.onboarding_debt_name_other,
} satisfies Record<NonNullable<ReturnType<typeof loanCategory>> | 'other', () => string>

/** "realkredit", "billån": the loan's name inside a sentence. */
export function loanName(loan: Loan) {
  return LOAN_NAMES[loanCategory(loan) ?? 'other']()
}

function filledFacts(loan: Loan, locale: string) {
  if (!loan.kind) return []
  const fields = LOAN_FIELDS[loan.kind]
  const rateType = fields.includes('rateType') ? rateTypeLabel(loan, locale) : ''
  return fields.filter(isNumberField).flatMap((field) => {
    const value = loan[field]
    if (value === null) return []
    const maximumFractionDigits = LOAN_NUMBER_RANGES[field].maxFractionDigits ?? 0
    const format = new Intl.NumberFormat(locale, { maximumFractionDigits }).format
    // A no-break space keeps a figure on one line with its unit when a narrow column wraps.
    const amount = `${format(value)}\u00a0${NUMBER_FIELDS[field].unit()}`
    return [
      { field, text: field === 'interestRate' && rateType ? `${amount} ${rateType}` : amount },
    ]
  })
}

/** "ca. 648.000 kr.", "1,5 % fast", "26 år": the kind's filled figures in field order. */
export function loanFacts(loan: Loan, locale: string) {
  return filledFacts(loan, locale).map(({ text }) => text)
}

/** "Rente" with "1,5 % fast": each figure after the debt, named by its field. */
export function loanFactLines(loan: Loan, locale: string) {
  return filledFacts(loan, locale)
    .slice(1)
    .map(({ field, text }) => ({ label: fieldName(field), text }))
}

/** "Mangler: rentetype, restløbetid.": what an unfinished loan still needs. */
export function loanMissing(loan: Loan) {
  const missing = missingFields(loan)
  if (missing.length === 0) return m.onboarding_debt_summary_incomplete()
  const fields = missing.map((field) => lower(fieldName(field))).join(', ')
  return m.onboarding_debt_missing_list({ fields })
}

/** "Restgæld", "Kategori": a field's short name, for a list of what is missing. */
export function fieldName(field: LoanField) {
  return (isNumberField(field) ? NUMBER_FIELDS[field] : CHOICE_FIELDS[field]).label()
}

/** "Skriv restgælden.": what to do about an empty field. */
export function fieldMissing(field: LoanField) {
  return (isNumberField(field) ? NUMBER_FIELDS[field].missing : CHOICE_FIELDS[field].missing)()
}

function lower(text: string) {
  return text.toLocaleLowerCase(getLocale())
}

function rateTypeLabel(loan: Loan, locale: string) {
  const option = CHOICE_FIELDS.rateType.options.find(([value]) => value === loan.rateType)
  return option ? option[1]().toLocaleLowerCase(locale) : ''
}

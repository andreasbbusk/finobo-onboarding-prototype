import type { RegisteredLoan } from '@finobo/api-contracts/generated/client'
import { MAX_LOANS_PER_CATEGORY } from '@finobo/api-contracts/generated/loan-limits'
import {
  LoanInput,
  LoanInputMortgage,
  loanInputCarLoanMonthlyPaymentMax,
  loanInputCarLoanMonthlyPaymentMin,
  loanInputMortgageInterestRateMax,
  loanInputMortgageInterestRateMin,
  loanInputMortgageInterestRateMultipleOf,
  loanInputMortgageRemainingDebtMax,
  loanInputMortgageRemainingDebtMin,
  loanInputMortgageRemainingTermYearsMax,
} from '@finobo/api-contracts/generated/zod'
import { z } from 'zod'

type LoanCategory = LoanInput['category']

const LOAN_CATEGORIES = LoanInput.options.flatMap<LoanCategory>(
  (option) => option.shape.category.options,
)

type HomeCategory = Extract<LoanCategory, 'realkredit' | 'banklaan'>

export type OtherLoanCategory = Exclude<LoanCategory, HomeCategory>

const isHomeCategory = (value: LoanCategory): value is HomeCategory =>
  value === 'realkredit' || value === 'banklaan'

const HOME_CATEGORIES = LOAN_CATEGORIES.filter(isHomeCategory)

const OTHER_LOAN_CATEGORIES = LOAN_CATEGORIES.filter(
  (value): value is OtherLoanCategory => !isHomeCategory(value),
)

export const LOAN_KINDS = [...HOME_CATEGORIES, 'other'] as const

export type LoanKind = (typeof LOAN_KINDS)[number]

const { rateType, repayment, variableSubtype, refinancingDate, remainingTermYears } =
  LoanInputMortgage.shape

/** The decimal places a `multipleOf` allows: 0.0001 gives 4, 0.01 gives 2, 1 gives 0. */
export const decimalsOf = (multipleOf: number) => Math.max(0, Math.round(-Math.log10(multipleOf)))

type NumberRange = { min: number; max: number; maxFractionDigits?: number }

// Every loan kind shares these bounds today. Give a kind its own range here once they differ.
export const LOAN_NUMBER_RANGES: Record<
  'remainingDebt' | 'interestRate' | 'remainingTermYears' | 'monthlyPayment',
  NumberRange
> = {
  remainingDebt: { min: loanInputMortgageRemainingDebtMin, max: loanInputMortgageRemainingDebtMax },
  interestRate: {
    min: loanInputMortgageInterestRateMin,
    max: loanInputMortgageInterestRateMax,
    maxFractionDigits: decimalsOf(loanInputMortgageInterestRateMultipleOf),
  },
  // The contract states this minimum only as a literal, so it is read off the schema.
  remainingTermYears: {
    min: remainingTermYears.minValue ?? 1,
    max: loanInputMortgageRemainingTermYearsMax,
  },
  monthlyPayment: {
    min: loanInputCarLoanMonthlyPaymentMin,
    max: loanInputCarLoanMonthlyPaymentMax,
  },
}

const rangedNumber = (field: keyof typeof LOAN_NUMBER_RANGES) =>
  z.number().min(LOAN_NUMBER_RANGES[field].min).max(LOAN_NUMBER_RANGES[field].max)

const remainingDebtSchema = rangedNumber('remainingDebt')
const interestRateSchema = rangedNumber('interestRate')

const estimatedFields = {
  rateType: rateType.nullable(),
  remainingDebt: remainingDebtSchema.nullable(),
  interestRate: interestRateSchema.nullable(),
  remainingTermYears: remainingTermYears.nullable(),
}

// The register describes one loan of one kind, so a loan uses its values only while on that kind.
const registerEntrySchema = z.object({
  ...estimatedFields,
  kind: z.enum(HOME_CATEGORIES),
  // Not asked in the step; a realkredit sends them on to the saved case and HubSpot.
  variableSubtype: variableSubtype.unwrap().nullable(),
  refinancingDate: refinancingDate.unwrap(),
})

const loanValuesSchema = z.object({
  otherCategory: z.enum(OTHER_LOAN_CATEGORIES).nullable(),
  repayment: repayment.nullable(),
  ...estimatedFields,
  monthlyPayment: rangedNumber('monthlyPayment').nullable(),
})

/** One loan as the user fills it in. Ranges and enums are the contract's, so a complete loan parses. */
export const loanSchema = loanValuesSchema.extend({
  id: z.uuid(),
  kind: z.enum(LOAN_KINDS).nullable(),
  registerEntry: registerEntrySchema.nullable(),
})

export type Loan = z.infer<typeof loanSchema>

export const BLANK_LOAN: Omit<Loan, 'id'> = {
  kind: null,
  otherCategory: null,
  rateType: null,
  repayment: null,
  remainingDebt: null,
  interestRate: null,
  remainingTermYears: null,
  monthlyPayment: null,
  registerEntry: null,
}

/** Choice and number names the form can render. `LOAN_FIELDS` may use only these. */
export type LoanField = Exclude<keyof Loan, 'kind' | 'id' | 'registerEntry'>

const HOME_LOAN_FIELDS = [
  'rateType',
  'repayment',
  'remainingDebt',
  'interestRate',
  'remainingTermYears',
] as const satisfies readonly LoanField[]

/** The fields each kind asks for, in display order. The one place a kind's fields change. */
export const LOAN_FIELDS: Record<LoanKind, readonly LoanField[]> = {
  realkredit: HOME_LOAN_FIELDS,
  banklaan: HOME_LOAN_FIELDS,
  other: ['otherCategory', 'remainingDebt', 'monthlyPayment', 'interestRate'],
}

/** The required fields still empty, in display order. None while the loan has no kind. */
export function missingFields(loan: Loan) {
  return loan.kind === null ? [] : LOAN_FIELDS[loan.kind].filter((field) => loan[field] === null)
}

export function isLoanComplete(loan: Loan) {
  return loan.kind !== null && missingFields(loan).length === 0
}

export function isUnconfirmedRegistered(loan: Loan) {
  return registerEntryFor(loan) !== null && !isLoanComplete(loan)
}

export function isHomeLoan(loan: Loan) {
  return loan.kind === 'realkredit' || loan.kind === 'banklaan'
}

export function toLoanInputs(loans: readonly Loan[]) {
  return loans.map((loan) => (isHomeLoan(loan) ? toHomeLoanInput(loan) : toOtherLoanInput(loan)))
}

function toHomeLoanInput(loan: Loan) {
  // The API uses an F-variant and a refinancing date on realkredit only.
  const mortgageEntry = loan.kind === 'realkredit' ? registerEntryFor(loan) : null
  return {
    id: loan.id,
    category: loanCategory(loan),
    rateType: loan.rateType ?? undefined,
    repayment: loan.repayment ?? undefined,
    remainingDebt: loan.remainingDebt,
    interestRate: loan.interestRate,
    remainingTermYears: loan.remainingTermYears,
    ...(mortgageEntry && {
      variableSubtype:
        loan.rateType === 'variabel' ? (mortgageEntry.variableSubtype ?? undefined) : undefined,
      refinancingDate: mortgageEntry.refinancingDate ?? undefined,
    }),
  }
}

function toOtherLoanInput(loan: Loan) {
  return {
    id: loan.id,
    category: loanCategory(loan),
    remainingDebt: loan.remainingDebt,
    interestRate: loan.interestRate,
    monthlyPayment: loan.monthlyPayment,
  }
}

/** Every stored loan filled in, and at least one of them a home loan. */
export function isDebtStepComplete(loans: readonly Loan[]) {
  return loans.some(isHomeLoan) && loans.every(isLoanComplete)
}

export function loanCategory(loan: Loan): LoanCategory | null {
  return loan.kind === 'other' ? loan.otherCategory : loan.kind
}

/** Whether the other loans already fill a category, so the loan at `editingIndex` can't take it. */
export function isCategoryFull(
  category: LoanCategory,
  loans: readonly Loan[],
  editingIndex?: number,
) {
  const taken = loans.filter(
    (loan, index) => index !== editingIndex && loanCategory(loan) === category,
  )
  return taken.length >= MAX_LOANS_PER_CATEGORY[category]
}

export function isKindFull(kind: LoanKind, loans: readonly Loan[], editingIndex?: number) {
  const categories = kind === 'other' ? OTHER_LOAN_CATEGORIES : [kind]
  return categories.every((category) => isCategoryFull(category, loans, editingIndex))
}

/** Loans with a remaining debt so far, and what they add up to. */
export function debtTotal(loans: readonly Loan[]) {
  const debts = loans.flatMap((loan) => (loan.remainingDebt === null ? [] : [loan.remainingDebt]))
  return { count: debts.length, sum: debts.reduce((total, debt) => total + debt, 0) }
}

function registerEntryFor(loan: Loan) {
  return loan.registerEntry?.kind === loan.kind ? loan.registerEntry : null
}

export function isEstimated(loan: Loan, field: LoanField) {
  const estimate: Partial<Record<LoanField, string | number | null>> = registerEntryFor(loan) ?? {}
  return loan[field] !== null && loan[field] === estimate[field]
}

export function isRegisterGap(loan: Loan, field: LoanField) {
  return (
    Object.hasOwn(estimatedFields, field) && registerEntryFor(loan) !== null && loan[field] === null
  )
}

/**
 * A switch of kind carries what the user typed: the kinds share their debt and rate, and the fields
 * one kind does not ask for stay put, unsent, for a switch back. What the register supplied is about
 * its own kind, so it leaves with that kind and returns with it.
 */
export function withKind(loan: Loan, kind: LoanKind): Loan {
  const { registerEntry } = loan
  const leaving = registerEntry !== null && registerEntry.kind === loan.kind
  const arriving = registerEntry !== null && registerEntry.kind === kind
  const carry = <T>(current: T | null, estimate: T | null | undefined) => {
    if (leaving && current === estimate) return null
    return arriving && current === null ? (estimate ?? null) : current
  }
  return {
    ...loan,
    kind,
    rateType: carry(loan.rateType, registerEntry?.rateType),
    remainingDebt: carry(loan.remainingDebt, registerEntry?.remainingDebt),
    interestRate: carry(loan.interestRate, registerEntry?.interestRate),
    remainingTermYears: carry(loan.remainingTermYears, registerEntry?.remainingTermYears),
  }
}

/** A loan the user picked a kind for and then left without typing anything. */
export function isEmptyLoan(loan: Loan) {
  const { id: _id, kind: _kind, registerEntry, ...values } = loan
  return registerEntry === null && Object.values(values).every((value) => value === null)
}

/** A registered loan the user has put under another kind. */
export function isOffRegister(loan: Loan) {
  return loan.registerEntry !== null && loan.kind !== null && loan.kind !== loan.registerEntry.kind
}

const validOrNull = <T>(schema: z.ZodType<T>, value: unknown) => {
  const parsed = schema.safeParse(value)
  return parsed.success ? parsed.data : null
}

export function replaceRegisteredLoans(
  loans: readonly Loan[],
  registeredLoans: readonly RegisteredLoan[],
): Loan[] {
  const kept = loans.filter((loan) => loan.registerEntry === null)
  for (const registeredLoan of registeredLoans) {
    if (isCategoryFull(registeredLoan.category, kept)) continue
    const values = {
      rateType: registeredLoan.rateType ?? null,
      remainingDebt: validOrNull(remainingDebtSchema, registeredLoan.remainingDebt),
      interestRate: validOrNull(interestRateSchema, registeredLoan.interestRate),
      remainingTermYears: validOrNull(remainingTermYears, registeredLoan.remainingTermYears),
    }
    kept.push({
      ...BLANK_LOAN,
      ...values,
      id: crypto.randomUUID(),
      kind: registeredLoan.category,
      registerEntry: {
        ...values,
        kind: registeredLoan.category,
        variableSubtype: registeredLoan.variableSubtype ?? null,
        refinancingDate: registeredLoan.refinancingDate,
      },
    })
  }
  return kept
}

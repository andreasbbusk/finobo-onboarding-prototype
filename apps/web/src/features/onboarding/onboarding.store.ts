import type {
  Attribution,
  EnrichedProperty,
  RegisteredLoan,
} from '@finobo/api-contracts/generated/client'
import {
  AddressSuggestion as AddressSuggestionSchema,
  Attribution as AttributionSchema,
  BookMeetingResponse,
  EnrichedProperty as EnrichedPropertySchema,
  EnrichAddressResponse,
  CalculateRefinancingResponse,
  CalculateRefinancingRequest,
  goalInputFreeTextMax,
} from '@finobo/api-contracts/generated/zod'
import { z } from 'zod'
import { create } from 'zustand'
import { createJSONStorage, persist } from 'zustand/middleware'

import {
  BLANK_CONTACT,
  type ContactDraft,
  contactDraftSchema,
  type PhoneProof,
  phoneProofSchema,
} from './lib/contact'
import { BLANK_HOUSEHOLD, clampHousehold, type Household, householdSchema } from './lib/household'
import { EXPENSES_RANGE, estimateRequest, fixedExpensesSchema } from './lib/expenses'
import { BLANK_INCOME, type Income, incomeSchema } from './lib/income'
import { type Loan, loanSchema, replaceRegisteredLoans } from './lib/loans'
import { orderPurposeOptions, PURPOSE_OPTIONS, type PurposeOption } from './lib/purpose-options'

/** v2, so data the old onboarding saved under v1 is never read. */
export const ONBOARDING_STORAGE_KEY = 'finobo-onboarding-v2'

const savedHomeSchema = z.object({
  address: AddressSuggestionSchema,
  /** What the lookup returned, kept apart from the user's corrections. */
  lookupResult: EnrichedPropertySchema,
  property: EnrichedPropertySchema,
  suggestedBank: EnrichAddressResponse.shape.suggestedBank.catch(null),
})

export type SavedHome = z.infer<typeof savedHomeSchema>

const purposeDraftSchema = z.object({
  options: z.array(z.enum(PURPOSE_OPTIONS)).transform(orderPurposeOptions),
  // A restored note over the cap would fail the calculation request, so cut it to what the textarea allows.
  note: z.string().transform((note) => note.slice(0, goalInputFreeTextMax)),
})

export type PurposeDraft = z.infer<typeof purposeDraftSchema>

const economicCheckSchema = z.enum(['accepted', 'declined']).nullable()

export type EconomicCheck = z.infer<typeof economicCheckSchema>

const calculationSchema = z
  .object({
    request: CalculateRefinancingRequest,
    response: CalculateRefinancingResponse,
  })
  .nullable()

export type SavedCalculation = NonNullable<z.infer<typeof calculationSchema>>

/** The zone travels with the booking, so the booked view never depends on the month shown. */
const bookingSchema = z.object({ booking: BookMeetingResponse, timeZone: z.string() }).nullable()

export type SavedBooking = NonNullable<z.infer<typeof bookingSchema>>

/**
 * Storage is outside the app's control, so a restore parses it before trusting it.
 * Each answer falls back on its own, so one stale field never costs the others.
 */
const persistedOnboardingSchema = z.object({
  attribution: AttributionSchema.optional().catch(undefined),
  home: savedHomeSchema.nullable().optional().catch(undefined),
  purpose: purposeDraftSchema.optional().catch(undefined),
  loans: z.array(loanSchema).optional().catch(undefined),
  household: householdSchema.optional().catch(undefined),
  bank: z.string().nullable().optional().catch(undefined),
  income: incomeSchema.optional().catch(undefined),
  fixedExpenses: fixedExpensesSchema.catch(null),
  contact: contactDraftSchema.optional().catch(undefined),
  phoneProof: phoneProofSchema.catch({ status: 'none' }),
  economicCheck: economicCheckSchema.catch(null),
  calculation: calculationSchema.catch(null),
  booking: bookingSchema.catch(null),
})

export interface OnboardingData {
  /** The first campaign the visitor landed with in this tab, sent with the lead. */
  attribution: Attribution
  home: SavedHome | null
  purpose: PurposeDraft
  loans: Loan[]
  household: Household
  /** The current bank, a name from the bank list. Null when the customer skipped it. */
  bank: string | null
  income: Income
  /** Fixed monthly expenses, saved on continue; null until then, while the step shows the estimate. */
  fixedExpenses: number | null
  contact: ContactDraft
  /** Mirrors the challenge and proof cookies, which outlive a refresh. */
  phoneProof: PhoneProof
  /** The answer to the free check offer; null until the user picks one. */
  economicCheck: EconomicCheck
  /** The calculator's last answer and the case it answered, so a refresh does not ask again. */
  calculation: SavedCalculation | null
  /** The initial lead last sent, as its JSON; null again when its call failed. Not saved, so a reload may send it again. */
  sentLead: string | null
  /** The booked call, so a refresh shows it instead of a picker that would book a second one. */
  booking: SavedBooking | null
}

interface OnboardingActions {
  reset: () => void
  setAttribution: (attribution: Attribution) => void
  setHome: (home: SavedHome | null) => void
  patchHomeProperty: (patch: Partial<EnrichedProperty>) => void
  setPurposeOptions: (selected: readonly PurposeOption[]) => void
  setPurposeNote: (note: string) => void
  setRegisteredLoans: (registeredLoans: readonly RegisteredLoan[]) => void
  addLoan: (loan: Loan) => void
  patchLoan: (id: string, patch: Partial<Loan>) => void
  removeLoan: (id: string) => void
  patchHousehold: (patch: Partial<Household>) => void
  setBank: (bank: string | null) => void
  patchIncome: (patch: Partial<Income>) => void
  setFixedExpenses: (fixedExpenses: number) => void
  patchContact: (patch: Partial<ContactDraft>) => void
  setPhoneProof: (phoneProof: PhoneProof) => void
  setEconomicCheck: (economicCheck: EconomicCheck) => void
  setCalculation: (calculation: SavedCalculation) => void
  setSentLead: (sentLead: string | null) => void
  setBooking: (booking: SavedBooking) => void
}

type OnboardingState = OnboardingData & OnboardingActions

const initialState: OnboardingData = {
  attribution: {},
  home: null,
  purpose: { options: [], note: '' },
  loans: [],
  household: BLANK_HOUSEHOLD,
  bank: null,
  income: BLANK_INCOME,
  fixedExpenses: null,
  contact: BLANK_CONTACT,
  phoneProof: { status: 'none' },
  economicCheck: null,
  calculation: null,
  sentLead: null,
  booking: null,
}

function restoreOnboarding(persisted: unknown, current: OnboardingState): OnboardingState {
  const parsed = persistedOnboardingSchema.safeParse(persisted)
  if (!parsed.success) return current
  const {
    attribution,
    home,
    purpose,
    loans,
    household,
    bank,
    income,
    fixedExpenses,
    contact,
    phoneProof,
    economicCheck,
    calculation,
    booking,
  } = parsed.data
  return {
    ...current,
    attribution: attribution ?? current.attribution,
    home: home ?? current.home,
    purpose: purpose ?? current.purpose,
    loans: loans ?? current.loans,
    household: household ?? current.household,
    bank: bank ?? current.bank,
    income: income ?? current.income,
    fixedExpenses,
    contact: contact ?? current.contact,
    phoneProof,
    economicCheck,
    calculation,
    booking,
  }
}

/** The saved expenses answer one household and income, so a change to either drops them for a new estimate. */
function keptExpenses(state: OnboardingData, household: Household, income: Income) {
  const before = JSON.stringify(estimateRequest(state.household, state.income))
  return before === JSON.stringify(estimateRequest(household, income)) ? state.fixedExpenses : null
}

/** The user's answers across the flow. The current step lives in the URL, not here. */
export const useOnboardingStore = create<OnboardingState>()(
  persist(
    (set) => ({
      ...initialState,
      reset: () => set({ ...initialState }),
      setAttribution: (attribution) => set({ attribution }),
      setHome: (home) => set({ home }),
      patchHomeProperty: (patch) =>
        set((state) =>
          state.home
            ? { home: { ...state.home, property: { ...state.home.property, ...patch } } }
            : state,
        ),
      setPurposeOptions: (selected) =>
        set((state) => ({
          purpose: { ...state.purpose, options: orderPurposeOptions(selected) },
        })),
      setPurposeNote: (note) => set((state) => ({ purpose: { ...state.purpose, note } })),
      setRegisteredLoans: (registeredLoans) =>
        set((state) => ({ loans: replaceRegisteredLoans(state.loans, registeredLoans) })),
      addLoan: (loan) => set((state) => ({ loans: [...state.loans, loan] })),
      patchLoan: (id, patch) =>
        set((state) => ({
          loans: state.loans.map((loan) => (loan.id === id ? { ...loan, ...patch } : loan)),
        })),
      removeLoan: (id) => set((state) => ({ loans: state.loans.filter((loan) => loan.id !== id) })),
      patchHousehold: (patch) =>
        set((state) => {
          const household = clampHousehold({ ...state.household, ...patch })
          // The second salary stays for a return to two adults; one adult's household ignores it.
          return {
            household,
            fixedExpenses: keptExpenses(state, household, state.income),
          }
        }),
      setBank: (bank) => set({ bank }),
      patchIncome: (patch) =>
        set((state) => {
          const income = { ...state.income, ...patch }
          return { income, fixedExpenses: keptExpenses(state, state.household, income) }
        }),
      // A typed decimal or an estimate past the cap would fail the restore schema and be lost on reload.
      setFixedExpenses: (fixedExpenses) =>
        set({
          fixedExpenses: Math.min(
            EXPENSES_RANGE.max,
            Math.max(EXPENSES_RANGE.min, Math.round(fixedExpenses)),
          ),
        }),
      patchContact: (patch) => set((state) => ({ contact: { ...state.contact, ...patch } })),
      setPhoneProof: (phoneProof) => set({ phoneProof }),
      setEconomicCheck: (economicCheck) => set({ economicCheck }),
      setCalculation: (calculation) => set({ calculation }),
      setSentLead: (sentLead) => set({ sentLead }),
      setBooking: (booking) => set({ booking }),
    }),
    {
      name: ONBOARDING_STORAGE_KEY,
      // The address and contact details are personal data, so they last only as long as the tab.
      storage: createJSONStorage(() => sessionStorage),
      partialize: (state) => ({
        attribution: state.attribution,
        home: state.home,
        purpose: state.purpose,
        loans: state.loans,
        household: state.household,
        bank: state.bank,
        income: state.income,
        fixedExpenses: state.fixedExpenses,
        contact: state.contact,
        phoneProof: state.phoneProof,
        economicCheck: state.economicCheck,
        calculation: state.calculation,
        booking: state.booking,
      }),
      merge: restoreOnboarding,
    },
  ),
)

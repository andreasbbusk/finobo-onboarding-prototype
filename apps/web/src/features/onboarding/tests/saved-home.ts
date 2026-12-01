import { BLANK_LOAN, type Loan } from '../lib/loans'
import type { SavedCalculation, SavedHome } from '../onboarding.store'

export const completeProperty = {
  address: 'Nørrebrogade 1',
  zipCode: 2200,
  city: 'København N',
  propertyType: 'Villa',
  squareMeters: 140,
  estimatedValue: 2_450_000,
  bbrNumber: null,
}

export const savedHome: SavedHome = {
  address: {
    id: 'addr-1',
    displayLabel: 'Nørrebrogade 1, 2200 København N',
    address: 'Nørrebrogade 1',
    zipCode: 2200,
    city: 'København N',
  },
  lookupResult: completeProperty,
  property: completeProperty,
  suggestedBank: null,
}

export const completeMortgage: Loan = {
  ...BLANK_LOAN,
  id: '3f6c1a52-8f0b-4b9a-9a53-6f2f7a1d0c01',
  kind: 'realkredit',
  rateType: 'fast',
  repayment: 'afdrag',
  remainingDebt: 1_200_000,
  interestRate: 4,
  remainingTermYears: 25,
}

export const calculation: SavedCalculation = {
  request: {
    propertyValue: 2_450_000,
    valueSource: 'user_input',
    loans: [
      {
        category: 'realkredit',
        rateType: 'fast',
        repayment: 'afdrag',
        remainingDebt: 1_200_000,
        interestRate: 4,
        remainingTermYears: 25,
      },
    ],
    email: 'anna@example.dk',
    consents: [
      { consentType: 'customer_service_communication', granted: true },
      { consentType: 'marketing_information', granted: true },
    ],
    property: completeProperty,
    household: { adults: 2, children: 1 },
  },
  response: {
    monthlySavings: 1_400,
    yearlySavings: 17_000,
    debtReduction: 30_000,
    freeEquity: 850_000,
    currentMonthlyPayment: 9_600,
    newMonthlyPayment: 8_200,
    loanToValue: 0.48,
    persisted: false,
    goals: [],
    caseId: '8b1d2c3e-4f5a-4b6c-9d7e-0f1a2b3c4d5e',
    currentLoanCount: 1,
    newLoanCount: 1,
  },
}

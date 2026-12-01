/** How a customer answers each onboarding step. A filler leaves its page by the step's own control; the walk checks arrival. */
import type { Locator, Page } from '@playwright/test'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import {
  type HousingLoanPayload,
  type HousingPayload,
  HOMES,
  suggestedBank,
} from '../fakes/homes/index.ts'
import { expect } from '../fixtures/test.ts'
import { BANKS } from '../stack/settings.ts'
import { OTP_CODE } from '../stack/settings.ts'
import type { JourneyContext, StepFillers } from './walk.ts'

function pressContinue(page: Page): Promise<void> {
  return page.getByRole('button', { name: m.onboarding_continue() }).click()
}

function balanceOf(loan: HousingLoanPayload): number {
  if (loan.principal_balance == null) throw new Error(`the home's ${loan.loan_type} has no balance`)
  return loan.principal_balance
}

async function confirmLoan(page: Page, loan: HousingLoanPayload): Promise<void> {
  // The register's debt, rate and term arrive filled in and marked as estimates for the customer to check.
  await expect(
    page.getByRole('textbox', { name: m.onboarding_debt_remaining_debt_label() }),
  ).toHaveValue(new Intl.NumberFormat(getLocale()).format(balanceOf(loan)))
  await expect(page.getByText(m.onboarding_debt_estimated(), { exact: true })).toHaveCount(3)
  await page.getByRole('radio', { name: m.onboarding_debt_repayment_afdrag() }).check()
  const saveButton = page.getByRole('button', { name: m.onboarding_debt_save() })
  await saveButton.click()
  // The closing editor stays on screen while it fades, and the next one would match beside it.
  await expect(saveButton).toHaveCount(0)
}

/** Types the address and picks its suggestion. */
export async function pickAddress(page: Page, address: string): Promise<void> {
  await page.getByRole('combobox', { name: m.onboarding_address_label() }).fill(address)
  // The option shows the street and the postcode apart, and while the new text loads the old address can still be listed.
  const [street = address] = address.split(',')
  await page.getByRole('option', { name: street }).click()
}

/** Fills the contact step's name and phone views, which sends the code and opens the code view. */
export async function sendPhoneCode({ page, customer }: JourneyContext): Promise<void> {
  await page
    .getByRole('textbox', { name: m.onboarding_contact_first_name() })
    .fill(customer.firstName)
  await page
    .getByRole('textbox', { name: m.onboarding_contact_last_name() })
    .fill(customer.lastName)
  await page.getByRole('textbox', { name: m.onboarding_contact_email() }).fill(customer.email)
  await page.getByRole('checkbox', { name: m.onboarding_contact_consent() }).check()
  await pressContinue(page)

  await page.getByRole('textbox', { name: m.onboarding_contact_phone_label() }).fill(customer.phone)
  await pressContinue(page)
}

/** The code's first box; a whole code typed there fills every box. */
export function codeField(page: Page): Locator {
  return page.getByRole('textbox', { name: m.onboarding_contact_code_label(), exact: true })
}

export const FILLERS = {
  '/onboarding/address': async ({ page, home }) => {
    await pickAddress(page, HOMES[home].address)
    await pressContinue(page)
  },

  '/onboarding/purpose': async ({ page }) => {
    await page.getByRole('checkbox', { name: m.onboarding_purpose_renovation() }).check()
    await pressContinue(page)
  },

  '/onboarding/debt': async ({ page, home }) => {
    // The register has no repayment type, so the customer confirms each loan with one.
    const { loans = [] }: HousingPayload = HOMES[home]
    for (const [index, loan] of loans.entries()) {
      if (index > 0) await page.getByRole('button', { name: m.onboarding_debt_resume() }).click()
      await confirmLoan(page, loan)
    }
    await page.getByRole('button', { name: m.onboarding_debt_continue() }).click()
  },

  '/onboarding/bank': async ({ page, home }) => {
    const suggested = suggestedBank(home)
    if (suggested) {
      await expect(page.getByText(m.onboarding_bank_registered(), { exact: true })).toBeVisible()
      await expect(page.getByText(suggested, { exact: true })).toBeVisible()
    } else {
      const [{ name: bank }] = BANKS
      await page.getByRole('combobox', { name: m.onboarding_bank_label() }).fill(bank)
      await page.getByRole('option', { name: bank, exact: true }).click()
    }
    await pressContinue(page)
  },

  '/onboarding/household': async ({ page }) => {
    await page.getByRole('button', { name: m.onboarding_household_adults_increase() }).click()
    await pressContinue(page)
  },

  '/onboarding/income': async ({ page }) => {
    const salaries = page.getByRole('textbox', { name: m.onboarding_income_salary_label() })
    // Two adults from the household step, so two salary fields.
    await expect(salaries).toHaveCount(2)
    for (const salary of await salaries.all()) await salary.fill('42000')
    await pressContinue(page)
  },

  '/onboarding/expenses': async ({ page }) => {
    await pressContinue(page)
  },

  '/onboarding/contact': async (context) => {
    await sendPhoneCode(context)
    await codeField(context.page).fill(OTP_CODE)
  },

  '/onboarding/economic-check': async ({ page }) => {
    await page.getByRole('button', { name: m.onboarding_economic_check_accept() }).click()
  },

  // The journey asserts the result. A cold first calculation can outlast the expect timeout under parallel workers.
  '/onboarding/result': async ({ page }) => {
    await expect(
      page.getByRole('status').filter({ hasText: m.onboarding_result_loading() }),
    ).toHaveCount(0, { timeout: 30_000 })
  },
} satisfies StepFillers

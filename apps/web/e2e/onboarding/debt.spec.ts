import type { Page } from '@playwright/test'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { HOMES } from '../fakes/homes/index.ts'
import { expect, test } from '../fixtures/test.ts'
import { FILLERS, pickAddress } from './fillers.ts'
import { walkOnboarding, walkOnboardingFrom } from './walk.ts'

const CAR_LOAN_DEBT = 85_000

async function addCarLoan(page: Page): Promise<void> {
  // The step opens the first registered loan; it closes, and fades out, before another can be added.
  const collapseButton = page.getByRole('button', {
    name: m.onboarding_debt_collapse_label({ number: 1 }),
  })
  await collapseButton.click()
  await expect(collapseButton).toHaveCount(0)
  await page.getByRole('button', { name: m.onboarding_debt_add() }).click()
  await page.getByRole('radio', { name: m.onboarding_debt_kind_other() }).check()
  await page.getByRole('radio', { name: m.onboarding_debt_other_car(), exact: true }).check()
  await page
    .getByRole('textbox', { name: m.onboarding_debt_remaining_debt_label() })
    .fill(String(CAR_LOAN_DEBT))
  await page.getByRole('textbox', { name: m.onboarding_debt_monthly_payment_label() }).fill('2500')
  await page.getByRole('textbox', { name: m.onboarding_debt_interest_rate_label() }).fill('6')
  const saveButton = page.getByRole('button', { name: m.onboarding_debt_save() })
  await saveButton.click()
  await expect(saveButton).toHaveCount(0)
}

async function changeAddress(page: Page, address: string): Promise<void> {
  for (const step of ['/onboarding/purpose', '/onboarding/address']) {
    await page.getByRole('button', { name: m.onboarding_back() }).click()
    await expect(page).toHaveURL(step)
  }
  await page.getByRole('button', { name: m.onboarding_address_change_label() }).click()
  await pickAddress(page, address)
  await page.getByRole('button', { name: m.onboarding_continue() }).click()
}

test('a home with no registered loans opens the debt step empty', async ({
  page,
  customer,
  sms,
}) => {
  await walkOnboarding({ page, customer, sms, home: 'noLoans' }, '/onboarding/debt')

  await expect(
    page.getByRole('heading', { name: m.onboarding_debt_loan_title({ number: 1 }), exact: true }),
  ).toBeVisible()
  await expect(page.getByRole('radio', { checked: true }), 'no loan kind is chosen').toHaveCount(0)
  await expect(page.getByText(m.onboarding_debt_estimated(), { exact: true })).toHaveCount(0)
})

test('switching address after the debt step swaps the registered loans and keeps the typed ones', async ({
  page,
  customer,
  sms,
}) => {
  const context = { page, customer, sms, home: 'complete' } as const
  await walkOnboarding(context, '/onboarding/debt')
  await addCarLoan(page)

  const [secondLoan] = HOMES.oneLoan.loans
  await changeAddress(page, HOMES.oneLoan.address)
  await FILLERS['/onboarding/purpose'](context)
  await expect(page).toHaveURL('/onboarding/debt')

  await expect(
    page.getByRole('textbox', { name: m.onboarding_debt_remaining_debt_label() }),
  ).toHaveValue(new Intl.NumberFormat(getLocale()).format(secondLoan.principal_balance))
  // `complete`'s two loans are gone: the total is the car loan and the new home's one loan.
  await expect(page.getByText(m.onboarding_debt_total({ count: 2 }), { exact: true })).toBeVisible()
  await expect(
    // The car loan's 85,000 and the one-loan home's 1,200,000, whole kroner with a non-breaking space before "kr.".
    page.getByText('1.285.000\u00A0kr.', { exact: true }),
  ).toBeVisible()
})

test('a corrected registered loan is the debt the result counts', async ({
  page,
  customer,
  sms,
}) => {
  const context = { page, customer, sms, home: 'complete' } as const
  await walkOnboarding(context, '/onboarding/bank')
  await page.getByRole('button', { name: m.onboarding_back() }).click()
  await expect(page).toHaveURL('/onboarding/debt')

  await page
    .getByRole('button', {
      name: m.onboarding_debt_row_title({ number: 1, kind: m.onboarding_debt_name_realkredit() }),
    })
    .click()
  await page
    .getByRole('textbox', { name: m.onboarding_debt_remaining_debt_label() })
    .fill('1500000')
  const saveButton = page.getByRole('button', { name: m.onboarding_debt_save() })
  await saveButton.click()
  await expect(saveButton).toHaveCount(0)
  await page.getByRole('button', { name: m.onboarding_debt_continue() }).click()
  await walkOnboardingFrom(context, '/onboarding/bank')

  // The corrected 1,500,000 and the bank loan's 240,000, written out; the register's 1,850,000 would give 2,09.
  await expect(page.getByText('1,74 mio.', { exact: true })).toHaveCount(2)
})

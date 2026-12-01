import * as m from '~/paraglide/messages.js'

import { HOMES, SUGGESTED_BANK } from '../fakes/homes/index.ts'
import { expect, test } from '../fixtures/test.ts'
import { pickAddress } from './fillers.ts'
import { walkOnboarding, walkOnboardingFrom } from './walk.ts'

for (const [home, bank] of [
  ['complete', SUGGESTED_BANK.complete],
  ['oneLoan', SUGGESTED_BANK.oneLoan],
] as const) {
  test(`a homeowner confirms ${bank} from the ${home} home's registered loans`, async ({
    page,
    customer,
    sms,
  }) => {
    await walkOnboarding({ page, customer, sms, home }, '/onboarding/bank')
    const source = page.getByText(m.onboarding_bank_registered(), { exact: true })
    await expect(page.getByText(bank, { exact: true })).toBeVisible()
    await expect(source).toBeVisible()
    await page.reload()
    await expect(source).toBeVisible()
    await page.getByRole('button', { name: m.onboarding_continue() }).click()
    await expect(page).toHaveURL('/onboarding/household')
    await page.goBack()
    await expect(page.getByText(bank, { exact: true })).toBeVisible()
    await expect(source).toHaveCount(0)
  })
}

test('a homeowner replaces the suggested bank with their own choice', async ({
  page,
  customer,
  sms,
}) => {
  await walkOnboarding({ page, customer, sms, home: 'complete' }, '/onboarding/bank')
  await page
    .getByRole('button', {
      name: m.onboarding_bank_registered_change_label({ bank: SUGGESTED_BANK.complete }),
    })
    .click()
  await page.getByRole('combobox', { name: m.onboarding_bank_label() }).fill(SUGGESTED_BANK.oneLoan)
  await page.getByRole('option', { name: SUGGESTED_BANK.oneLoan, exact: true }).click()
  await expect(page.getByText(m.onboarding_bank_registered(), { exact: true })).toHaveCount(0)
  await page.reload()
  await expect(page.getByText(SUGGESTED_BANK.oneLoan, { exact: true })).toBeVisible()
  await expect(page.getByText(m.onboarding_bank_registered(), { exact: true })).toHaveCount(0)
})

test("a confirmed suggestion gives way to the new home's bank", async ({ page, customer, sms }) => {
  await walkOnboarding({ page, customer, sms, home: 'complete' }, '/onboarding/bank')
  await page.getByRole('button', { name: m.onboarding_continue() }).click()
  await expect(page).toHaveURL('/onboarding/household')

  for (const step of [
    '/onboarding/bank',
    '/onboarding/debt',
    '/onboarding/purpose',
    '/onboarding/address',
  ] as const) {
    await page.getByRole('button', { name: m.onboarding_back() }).click()
    await expect(page).toHaveURL(step)
  }
  await page.getByRole('button', { name: m.onboarding_address_change_label() }).click()
  await pickAddress(page, HOMES.oneLoan.address)
  await page.getByRole('button', { name: m.onboarding_continue() }).click()
  await walkOnboardingFrom(
    { page, customer, sms, home: 'oneLoan' },
    '/onboarding/purpose',
    '/onboarding/bank',
  )

  await expect(page.getByText(SUGGESTED_BANK.oneLoan, { exact: true })).toBeVisible()
  await expect(page.getByText(m.onboarding_bank_registered(), { exact: true })).toBeVisible()
  await expect(page.getByText(SUGGESTED_BANK.complete, { exact: true })).toHaveCount(0)
})

test('a homeowner can skip the suggested bank', async ({ page, customer, sms }) => {
  await walkOnboarding({ page, customer, sms, home: 'complete' }, '/onboarding/bank')
  await expect(page.getByText(m.onboarding_bank_registered(), { exact: true })).toBeVisible()
  await page.getByRole('button', { name: m.onboarding_skip() }).click()
  await expect(page).toHaveURL('/onboarding/household')
})

import type { Page } from '@playwright/test'

import * as m from '~/paraglide/messages.js'

import { HOMES } from '../fakes/homes/index.ts'
import { expect, test } from '../fixtures/test.ts'
import { pickAddress } from './fillers.ts'

// No home holds this address, so the fake's autocomplete answers 404, as Raadtilbolig does for an unknown query.
const UNKNOWN_ADDRESS = 'Findesikkevej 404, 8000 Aarhus C'

/** Checks the step opened with no type, area or value, fills in all three and continues. */
async function fillInTypeAreaAndValue(page: Page): Promise<void> {
  const continueButton = page.getByRole('button', { name: m.onboarding_continue() })
  await expect(page.getByText(m.onboarding_property_type_missing(), { exact: true })).toBeVisible()
  await expect(continueButton).toBeDisabled()

  await page.getByRole('radio', { name: m.onboarding_property_type_house() }).check()
  const size = page.getByRole('textbox', { name: m.onboarding_property_size_label() })
  const value = page.getByRole('textbox', { name: m.onboarding_property_value_label() })
  await expect(size).toHaveValue('')
  await expect(value).toHaveValue('')
  await size.fill('120')
  await value.fill('2500000')
  await continueButton.click()

  await expect(page, 'the step lets the customer on').toHaveURL('/onboarding/purpose')
}

test('a homeowner whose home the register knows only in part fills in the rest and moves on', async ({
  page,
}) => {
  await page.goto('/onboarding')
  await pickAddress(page, HOMES.bare.address)
  await fillInTypeAreaAndValue(page)
})

test('an address the register cannot find says so', async ({ page }) => {
  await page.goto('/onboarding')
  await page.getByRole('combobox', { name: m.onboarding_address_label() }).fill(UNKNOWN_ADDRESS)

  // The combobox repeats the message in a screen-reader status; the paragraph is the one on screen.
  await expect(
    page.getByRole('paragraph').filter({ hasText: m.onboarding_address_no_results() }),
  ).toBeVisible()
})

test('a Raadtilbolig outage opens the step with no type, area or value, and the customer fills them in and moves on', async ({
  page,
}) => {
  await page.goto('/onboarding')
  await pickAddress(page, HOMES.lookupDown.address)
  await fillInTypeAreaAndValue(page)
})

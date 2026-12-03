import type { Page } from '@playwright/test'

import * as m from '~/paraglide/messages.js'

import { HOMES } from '../fakes/homes/index.ts'
import { expect, test } from '../fixtures/test.ts'
import { pickAddress } from './fillers.ts'

// No home holds this address, so the fake's autocomplete answers 404, as Raadtilbolig does for an unknown query.
const UNKNOWN_ADDRESS = 'Findesikkevej 404, 8000 Aarhus C'

function recordColumnPositions(page: Page) {
  return page.locator('[data-layout]').evaluate(async (layout) => {
    const aside = layout.querySelector('[data-aside]')
    const step = layout.querySelector('[data-step-area]')
    if (!aside || !step) throw new Error('The address layout is missing a column')

    const read = () => ({
      aside: aside.getBoundingClientRect().x,
      step: step.getBoundingClientRect().x,
    })
    const start = read()
    const frame = () => new Promise<number>((resolve) => requestAnimationFrame(resolve))
    while (layout.getAttribute('data-layout') !== 'split') await frame()

    const until = performance.now() + 500
    const frames: (typeof start)[] = []
    do {
      frames.push(read())
    } while ((await frame()) < until)
    return { start, end: read(), frames }
  })
}

test.describe('desktop address selection', () => {
  test.use({ viewport: { width: 1440, height: 900 }, isMobile: false })

  for (const reducedMotion of ['no-preference', 'reduce'] as const) {
    test(`the columns split with reduced motion set to ${reducedMotion}`, async ({ page }) => {
      await page.emulateMedia({ reducedMotion })
      await page.goto('/onboarding')
      await expect(page.getByRole('combobox', { name: m.onboarding_address_label() })).toBeVisible()
      const positions = recordColumnPositions(page)
      await pickAddress(page, HOMES.bare.address)
      await expect(page.getByRole('button', { name: m.onboarding_continue() })).toBeVisible()

      const { start, end, frames } = await positions
      expect(end.aside).toBeLessThan(start.aside)
      expect(end.step).toBeGreaterThan(start.step)
      for (const column of ['aside', 'step'] as const) {
        const movedBetweenFrames = frames.some((frame) => Math.abs(frame[column] - end[column]) > 1)
        expect(movedBetweenFrames, `${column} moved after the layout split`).toBe(
          reducedMotion === 'no-preference',
        )
      }
    })
  }
})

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

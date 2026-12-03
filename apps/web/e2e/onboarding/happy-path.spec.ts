import type { Page } from '@playwright/test'

import * as m from '~/paraglide/messages.js'

import { HOMES } from '../fakes/homes/index.ts'
import { expect, test } from '../fixtures/test.ts'
import { pickAddress } from './fillers.ts'
import { walkOnboarding } from './walk.ts'

// The booked line with any weekday and date (the paragraph goes on after it), since the card offers the stub calendar's first free day after today.
function bookedLineAt(time: string): RegExp {
  const line = m.onboarding_result_booked_when({ weekday: 'WEEKDAY', date: 'DATE', time })
  const escaped = line.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
  return new RegExp(`^${escaped.replace('WEEKDAY', '.+').replace('DATE', '.+')}`)
}

// The projects book in parallel against two consultants per time: desktop and phone-webkit share one of the day's two
// times, phone takes the other, and a retry moves on, since its first attempt's booking still holds. By project, not
// customer: other journeys draw customer numbers too, so three bookings could all land on one time.
// shortcut: assumes three projects, one booking journey and two consultants per time in the stub calendar; make the
// Test calendar capacity-free in the API before adding a fourth project or a second booking journey.
async function bookATime(page: Page): Promise<string> {
  const { project, config, retry } = test.info()
  const attempt =
    config.projects.findIndex(({ name }) => name === project.name) + retry * config.projects.length
  const times = page.getByRole('button', { name: /^\d{2}[.:]\d{2}$/ })
  await expect(times.first()).toBeVisible()
  const timeButton = times.nth(attempt % (await times.count()))
  const time = (await timeButton.textContent())?.trim() ?? ''
  await timeButton.click()
  await page
    .getByRole('button', { name: m.onboarding_result_booking_confirm_time({ time }) })
    .click()
  return time
}

test('a homeowner with a fully registered home books a call from their result', async ({
  page,
  customer,
}) => {
  await walkOnboarding({ page, customer, home: 'complete' })

  for (const row of [
    m.onboarding_result_row_payment(),
    m.onboarding_result_row_loans(),
    m.onboarding_result_row_debt(),
  ]) {
    await expect(page.getByText(row, { exact: true })).toBeVisible()
  }
  // The complete home's 1,850,000 and 240,000, written out so a broken formatter cannot agree with itself.
  // Refinancing keeps the debt, so the value shows in both the today and new columns.
  await expect(page.getByText('2,09 mio.', { exact: true })).toHaveCount(2)

  const time = await bookATime(page)
  await expect(
    page.getByRole('heading', { name: m.onboarding_result_booked_title() }),
  ).toBeVisible()
  await expect(page.getByText(bookedLineAt(time))).toBeVisible()
})

test('desktop step actions sit under the form instead of covering it', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop', 'The step actions are desktop-only')
  await page.setViewportSize({ width: 1440, height: 600 })
  await page.goto('/onboarding')
  await pickAddress(page, HOMES.complete.address)
  const actions = page.locator('[data-step-actions]')
  const next = actions.getByRole('button', { name: m.onboarding_continue() })
  const back = page.getByRole('button', { name: m.onboarding_back(), exact: true })
  const formEdge = page.locator('[data-step-area]')
  await next.scrollIntoViewIfNeeded()
  await expect(next).toBeInViewport()
  await expect(back).toHaveCount(0)
  const form = await formEdge.boundingBox()
  const button = await next.boundingBox()
  // The form ends before the buttons, and a lone primary sits centred under the column.
  expect(form && button && form.y + form.height).toBeLessThanOrEqual((button?.y ?? 0) + 1)
  expect(
    form && button ? Math.abs(form.x + form.width / 2 - (button.x + button.width / 2)) : Infinity,
  ).toBeLessThan(1)
  expect(
    await actions.evaluate(
      (bar) =>
        getComputedStyle(bar).backgroundColor === getComputedStyle(document.body).backgroundColor,
    ),
  ).toBe(true)

  const insets = await next.evaluate((button) => {
    const bounds = button.getBoundingClientRect()
    const bar = button.closest('[data-step-actions]')?.getBoundingClientRect()
    return bar ? [bounds.top - bar.top, bar.bottom - bounds.bottom] : []
  })
  expect(insets).toHaveLength(2)
  expect(insets[0]).toBeGreaterThanOrEqual(20)
  expect(insets[1]).toBeGreaterThanOrEqual(32)

  const position = await next.boundingBox()
  await page.evaluate(() => window.scrollBy(0, 40))
  await expect.poll(() => page.evaluate(() => window.scrollY)).toBeGreaterThan(0)
  await expect.poll(async () => (await next.boundingBox())?.y ?? 0).toBeLessThan(position?.y ?? 0)
  await next.click()
  await expect(page).toHaveURL('/onboarding/purpose')
  await expect(back).toBeInViewport()
  await back.click()
  await expect(page).toHaveURL('/onboarding/address')
})

test('desktop loans can be reviewed and reopened for editing', async ({ page, customer }, info) => {
  test.skip(info.project.name !== 'desktop', 'The review panel is desktop-only')
  await walkOnboarding({ page, customer, home: 'oneLoan' }, '/onboarding/debt')
  const panel = page.locator('[data-open-loan]')
  const list = page.locator('[data-loan-list]')
  const debt = panel.getByRole('textbox', { name: m.onboarding_debt_remaining_debt_label() })
  const close = list.getByRole('button', { name: new RegExp(m.onboarding_debt_collapse()) })
  const edit = panel.getByRole('button', { name: m.onboarding_debt_edit(), exact: true })

  await expect(list.getByText(m.onboarding_debt_total({ count: 1 }))).toHaveCount(0)
  await expect(close).toHaveCount(0)
  await page.getByRole('button', { name: m.onboarding_debt_continue(), exact: true }).click()
  await expect(
    panel.getByText(m.onboarding_debt_missing_repayment(), { exact: true }),
  ).toBeVisible()
  await panel.getByRole('radio', { name: m.onboarding_debt_repayment_afdrag() }).check()
  await expect(debt).toBeVisible()
  await close.focus()
  await close.press('Enter')
  await expect(edit).toBeVisible()
  await expect(debt).toHaveCount(0)
  await expect(panel.getByRole('heading')).toBeFocused()
  await expect(list.getByText(m.onboarding_debt_edit(), { exact: true })).toHaveCount(0)

  await edit.click()
  await debt.clear()
  await expect(close).toHaveCount(0)
  await debt.fill('1100000')
  await close.click()
  await expect(panel.getByText('1.100.000\u00A0kr.', { exact: true })).toBeVisible()
  await page.reload()
  await expect(edit).toBeVisible()
  await expect(panel.getByText('1.100.000\u00A0kr.', { exact: true })).toBeVisible()
})

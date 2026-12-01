import type { Page } from '@playwright/test'

import * as m from '~/paraglide/messages.js'

import { expect, test } from '../fixtures/test.ts'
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
  sms,
}) => {
  await walkOnboarding({ page, customer, sms, home: 'complete' })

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

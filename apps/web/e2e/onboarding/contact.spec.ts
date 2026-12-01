import * as m from '~/paraglide/messages.js'

import { expect, test } from '../fixtures/test.ts'
import { codeField, sendPhoneCode } from './fillers.ts'
import { walkOnboarding, walkOnboardingFrom } from './walk.ts'

/** The sent code with its last digit changed, so it can never match by chance. */
function wrongCodeFor(code: string): string {
  const last = Number(code.at(-1))
  return `${code.slice(0, -1)}${(last + 1) % 10}`
}

test('a wrong phone code says so, the right one moves on, and declining the economic check shows the declined booking', async ({
  page,
  customer,
  sms,
}) => {
  const context = { page, customer, sms, home: 'complete' } as const
  await walkOnboarding(context, '/onboarding/contact')
  await sendPhoneCode(context)
  const code = await sms.nextCode()

  await codeField(page).fill(wrongCodeFor(code))
  await expect(
    page.getByRole('alert').filter({ hasText: m.onboarding_error_invalid_verification_code() }),
  ).toBeVisible()

  await codeField(page).fill(code)
  await expect(page, 'the right code opens the next step').toHaveURL('/onboarding/economic-check')

  await page.getByRole('button', { name: m.onboarding_economic_check_decline() }).click()
  // The heading renders once the first calculation answers, which can outlast the expect timeout under parallel workers.
  await expect(
    page.getByRole('heading', { name: m.onboarding_result_booking_title_declined() }),
  ).toBeVisible({ timeout: 30_000 })
})

// Here, since the code view is the one reload that has to survive more than answers: the sent code it waits for.
test('a reload mid-flow, and on the code view, keeps the answers', async ({
  page,
  customer,
  sms,
}) => {
  const context = { page, customer, sms, home: 'complete' } as const
  await walkOnboarding(context, '/onboarding/income')

  await page.reload()
  await expect(page, 'the reload stays on the step').toHaveURL('/onboarding/income')

  await walkOnboardingFrom(context, '/onboarding/income', '/onboarding/contact')
  await sendPhoneCode(context)
  await expect(codeField(page)).toBeVisible()

  await page.reload()
  await expect(page, 'the reload stays on the code view').toHaveURL(
    /\/onboarding\/contact\?view=code/,
  )
  await codeField(page).fill(await sms.nextCode())
  await expect(page, 'the code sent before the reload still opens the next step').toHaveURL(
    '/onboarding/economic-check',
  )
})

/** The `test` every suite imports: it adds a unique `customer` and fails a journey whose page logs an error. */
import { expect, test as base } from '@playwright/test'
import { z } from 'zod'

import { FAKE_PREFIX, URLS } from '../stack/settings.ts'
import { type Customer, customerFor } from './customer.ts'

export { expect }

const customerSequence = z.object({ seq: z.number() })

export const test = base.extend<{ customer: Customer; pageErrors: void }>({
  // Plain fetch: Playwright's `request` depends on `extraHTTPHeaders`, which depends on `customer`.
  customer: async ({}, use) => {
    const response = await fetch(`${URLS.fakes}${FAKE_PREFIX.control}customers`, { method: 'POST' })
    if (!response.ok) throw new Error(`the fake refused a customer: ${response.status}`)
    await use(customerFor(customerSequence.parse(await response.json()).seq))
  },

  extraHTTPHeaders: async ({ customer }, use) => {
    await use({ 'x-forwarded-for': customer.ip })
  },

  // The production build logs nothing on the happy path, so any error is new: an exception (React reports a hydration
  // mismatch as one), a console.error or a failed asset.
  pageErrors: [
    async ({ page }, use) => {
      // The footer's Trustpilot widget is the one live third-party script; an empty answer keeps its errors out.
      await page.route('https://widget.trustpilot.com/**', (route) =>
        route.fulfill({ contentType: 'text/javascript', body: '' }),
      )
      const errors: string[] = []
      page.on('pageerror', (error) => errors.push(error.message))
      page.on('console', (message) => {
        if (message.type() === 'error') errors.push(message.text())
      })
      await use()
      expect(errors, 'the page logged no errors').toEqual([])
    },
    { auto: true },
  ],
})

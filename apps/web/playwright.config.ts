import { defineConfig, devices } from '@playwright/test'

import { URLS, WEB_ENVIRONMENT } from './e2e/stack/settings.ts'

const CI = Boolean(process.env.CI)

export default defineConfig({
  testDir: './e2e',
  // A journey takes about 10 s locally; a slower CI runner must not hit the 30 s default.
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: true,
  forbidOnly: CI,
  retries: CI ? 1 : 0,
  reporter: CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: URLS.web,
    locale: 'da-DK',
    timezoneId: 'Europe/Copenhagen',
    trace: 'retain-on-failure',
  },
  // Most customers are on an iPhone, so WebKit carries every journey and the other two keep the happy path.
  projects: [
    {
      name: 'desktop',
      testMatch: 'onboarding/happy-path.spec.ts',
      use: { ...devices['Desktop Chrome'] },
    },
    { name: 'phone', testMatch: 'onboarding/happy-path.spec.ts', use: { ...devices['Pixel 7'] } },
    { name: 'phone-webkit', use: { ...devices['iPhone 15'] } },
  ],
  // Never reuse a server: it would carry a previous run's inboxes and rows. Web builds through
  // Turbo so `sync-brand` writes the gitignored brand assets a fresh clone lacks.
  webServer: [
    {
      command: 'node e2e/stack/start-api.ts',
      url: URLS.apiHealth,
      // The API logs nothing in Test; this shows the docker, build and migrator output.
      stdout: 'pipe',
      // A cold run pulls Postgres and builds the .NET solution twice (migrator, API).
      timeout: 5 * 60_000,
      reuseExistingServer: false,
    },
    {
      command: 'node e2e/fakes/server.ts',
      url: URLS.fakesHealth,
      reuseExistingServer: false,
    },
    {
      command: 'pnpm turbo run build --filter=@finobo/web && pnpm start',
      url: URLS.web,
      env: WEB_ENVIRONMENT,
      timeout: 3 * 60_000,
      reuseExistingServer: false,
    },
  ],
})

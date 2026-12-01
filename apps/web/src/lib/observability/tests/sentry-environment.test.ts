import { expect, it } from 'vitest'

import { sentryEnvironmentOptions } from '../sentry-environment'

it.each([
  ['app.finobo.dk', 'production'],
  ['app.beta.finobo.dk', 'staging'],
  ['ca-finobo-web-pr-12.example.azurecontainerapps.io', 'development'],
  ['localhost', 'local'],
  ['app.finobo.dev', 'local'],
])('reports %s as %s and samples every trace', (hostname, environment) => {
  expect(sentryEnvironmentOptions(hostname)).toStrictEqual({ environment, tracesSampleRate: 1 })
})

import * as Sentry from '@sentry/react'

import { clientEnv } from '~/lib/env'

import { sentryEnvironmentOptions } from './sentry-environment'
import { scrubBeforeSend, scrubBeforeSendTransaction } from './sentry-pii-scrubber'

export function initSentryBrowser(): void {
  const dsn = clientEnv.VITE_SENTRY_DSN
  if (!dsn) return
  Sentry.init({
    dsn,
    release: clientEnv.VITE_SENTRY_RELEASE,
    ...sentryEnvironmentOptions(window.location.hostname),
    beforeSend: scrubBeforeSend,
    beforeSendTransaction: scrubBeforeSendTransaction,
    // Report only errors thrown from our own bundle. Scripts that in-app browsers (Facebook's iabjs://,
    // Instagram's inline bridge), extensions and third-party tags run are not our code and are noise.
    allowUrls: [`${window.location.origin}/assets/`],
  })
}

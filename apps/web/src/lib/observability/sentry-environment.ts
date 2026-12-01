import { APP_HOST_ENVIRONMENTS } from '~/lib/analytics/app-hosts'

/** The environment Sentry reports for the app served at this host, and its trace sample rate, as the API's. */
export function sentryEnvironmentOptions(hostname: string) {
  // Every deployed image runs NODE_ENV=production, so only the host tells the environments apart.
  // *.finobo.dev is local dev behind Caddy (README, HTTPS dev domains), like localhost.
  const isLocal = hostname === 'localhost' || hostname.endsWith('.finobo.dev')
  const environment = APP_HOST_ENVIRONMENTS[hostname] ?? (isLocal ? 'local' : 'development')
  return { environment, tracesSampleRate: 1 }
}

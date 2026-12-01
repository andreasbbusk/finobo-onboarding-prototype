/** The e2e stack's one source of truth: ports, URLs, test-only secrets and each process's environment. Erasable TS only, since Node runs it directly. */

/** Dev ports plus 100, so a running dev stack and an e2e run never collide. */
export const PORTS = { web: 3100, api: 4101, fakes: 4102, postgres: 8522 } as const

// Plain http, so the production build sets no Secure cookie or https-only header (`servesHttps` in `src/lib/env.ts`):
// WebKit sends neither back to http, not even on localhost.
const WEB_URL = `http://localhost:${PORTS.web}`
const API_URL = `http://127.0.0.1:${PORTS.api}`
const FAKES_URL = `http://127.0.0.1:${PORTS.fakes}`

/** Path prefixes on the one fake server; the API's base addresses and the fake's router both read them. */
export const FAKE_PREFIX = {
  inMobile: '/inmobile/',
  raadtilbolig: '/raadtilbolig/',
  control: '/_e2e/',
} as const

const SECRETS = {
  trustedProxy: 'e2e-trusted-proxy-secret',
  appPassword: 'e2e-app-password',
  inMobileApiKey: 'e2e-inmobile-key',
  raadtilboligClientId: 'e2e-raadtilbolig-client',
  raadtilboligClientSecret: 'e2e-raadtilbolig-secret',
  meetingsEmailKey: 'e2e-meetings-email-key',
} as const

/** The bank list `start-api.ts` stores, since `Test` has no HubSpot to copy it from. "Anden bank" is the other-bank option. */
export const BANKS = [
  { name: 'Danske Bank', value: '61126228' },
  { name: 'Nordea', value: '25992180' },
  { name: 'Anden bank', value: 'other' },
] as const

export const DATABASE = {
  // Its own compose project, so `down --volumes` never reaches the dev volume.
  composeProject: 'finobo-e2e',
  container: 'finobo-e2e-postgres',
  appPassword: SECRETS.appPassword,
  superuser: `Host=127.0.0.1;Port=${PORTS.postgres};Database=postgres;Username=postgres;Password=postgres`,
  app: `Host=127.0.0.1;Port=${PORTS.postgres};Database=postgres;Username=finobo_app;Password=${SECRETS.appPassword}`,
} as const

export const URLS = {
  web: WEB_URL,
  apiHealth: `${API_URL}/health`,
  fakes: FAKES_URL,
  fakesHealth: `${FAKES_URL}${FAKE_PREFIX.control}health`,
} as const

/** The variables `.devcontainer/docker-compose.yml` reads for the postgres service. */
export const COMPOSE_ENVIRONMENT = {
  FINOBO_DB_CONTAINER: DATABASE.container,
  FINOBO_DB_PORT: String(PORTS.postgres),
} as const

// In `Test` the onboarding proof secret falls back to TrustedProxy:Secret, so it is not set here.
export const API_ENVIRONMENT = {
  // WebApplication gives DOTNET_ENVIRONMENT precedence over ASPNETCORE_ENVIRONMENT inherited from the shell.
  DOTNET_ENVIRONMENT: 'Test',
  ASPNETCORE_URLS: API_URL,
  ConnectionStrings__Platform: DATABASE.app,
  TrustedProxy__Secret: SECRETS.trustedProxy,
  InMobile__ApiKey: SECRETS.inMobileApiKey,
  InMobile__Sender: 'Finobo',
  InMobile__BaseAddress: `${FAKES_URL}${FAKE_PREFIX.inMobile}`,
  Raadtilbolig__BaseAddress: `${FAKES_URL}${FAKE_PREFIX.raadtilbolig}`,
  Raadtilbolig__CognitoTokenUrl: `${FAKES_URL}${FAKE_PREFIX.raadtilbolig}oauth2/token`,
  Raadtilbolig__CognitoClientId: SECRETS.raadtilboligClientId,
  Raadtilbolig__CognitoClientSecret: SECRETS.raadtilboligClientSecret,
  Meetings__EmailKeySecret: SECRETS.meetingsEmailKey,
} as const

// NODE_ENV=production drops the dev fallbacks in `src/lib/env.ts`, so the proof secret is explicit.
// Reusing the proxy secret for it is test-only: the API allows that fallback only in Development and Test.
// The empty VITE_ and Sentry values beat a developer's shell and `.env.local`, so a run never reports or uploads.
export const WEB_ENVIRONMENT = {
  NODE_ENV: 'production',
  PORT: String(PORTS.web),
  API_URL,
  WEB_APP_URL: WEB_URL,
  TRUSTED_PROXY_SECRET: SECRETS.trustedProxy,
  ONBOARDING_PROOF_SECRET: SECRETS.trustedProxy,
  VITE_POSTHOG_PROJECT_TOKEN: '',
  VITE_SENTRY_DSN: '',
  SENTRY_AUTH_TOKEN: '',
} as const

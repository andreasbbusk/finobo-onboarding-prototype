import type { QueryClient } from '@tanstack/react-query'
import { QueryClientProvider } from '@tanstack/react-query'
import { ReactQueryDevtools } from '@tanstack/react-query-devtools'
import type { ErrorComponentProps } from '@tanstack/react-router'
import {
  createRootRouteWithContext,
  HeadContent,
  Outlet,
  Scripts,
  useRouter,
} from '@tanstack/react-router'
import { MotionConfig } from 'motion/react'
import { useEffect } from 'react'
import type { ReactNode } from 'react'
import { ToastProvider, ToastViewport } from '@finobo/ui'

import { gtmBootstrapScript, gtmNoscriptSrc, trackPageViews } from '~/lib/analytics/gtm'
import { ErrorFallback } from '~/components/ui/ErrorFallback'
import { NotFound } from '~/components/ui/NotFound'
import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'
import appCss from '~/styles/globals.css?url'

interface RootContext {
  queryClient: QueryClient
}

export const Route = createRootRouteWithContext<RootContext>()({
  head: () => ({
    meta: [
      { charSet: 'utf-8' },
      {
        name: 'viewport',
        content: 'width=device-width, initial-scale=1, viewport-fit=cover',
      },
      { title: 'Finobo' },
      { name: 'description', content: 'Finobo Platform' },
      { name: 'theme-color', content: '#ffffff' },
    ],
    links: [
      { rel: 'icon', href: '/favicon.ico', sizes: '32x32' },
      { rel: 'icon', href: '/icon.svg', type: 'image/svg+xml' },
      { rel: 'stylesheet', href: appCss },
    ],
  }),
  component: RootComponent,
  errorComponent: RootError,
  notFoundComponent: RootNotFound,
})

function RootComponent() {
  const { queryClient } = Route.useRouteContext()
  const router = useRouter()
  const locale = getLocale()

  useEffect(() => {
    // Dynamic import keeps browser-only SDKs out of the SSR module graph.
    // Do not name these files `*.client.ts` — Start denies that pattern on the server.
    void import('~/lib/observability/sentry-browser').then((mod) => {
      mod.initSentryBrowser()
    })
    void import('~/lib/analytics/posthog-init').then((mod) => {
      mod.initPostHog()
    })
  }, [])

  useEffect(() => trackPageViews(router), [router])

  return (
    <RootDocument locale={locale}>
      <QueryClientProvider client={queryClient}>
        {/* Every Motion animation in the app respects the reduced-motion setting. */}
        <MotionConfig reducedMotion="user">
          <ToastProvider label={m.ui_notification()}>
            <Outlet />
            {/* Base UI moves focus here with F6. The words come from the catalog. */}
            <ToastViewport label={m.ui_notifications_region({ hotkey: '{hotkey}' })} />
          </ToastProvider>
        </MotionConfig>
        {import.meta.env.DEV ? <ReactQueryDevtools initialIsOpen={false} /> : null}
      </QueryClientProvider>
    </RootDocument>
  )
}

function RootError({ error, reset }: ErrorComponentProps) {
  return (
    <RootDocument locale={getLocale()}>
      <ErrorFallback error={error} reset={reset} />
      <Scripts />
    </RootDocument>
  )
}

function RootNotFound() {
  return (
    <RootDocument locale={getLocale()}>
      <NotFound />
    </RootDocument>
  )
}

function RootDocument({ children, locale }: { children: ReactNode; locale: string }) {
  return (
    <html lang={locale} className="antialiased" suppressHydrationWarning>
      <head>
        {/* Not in head().scripts: TanStack re-runs those inline scripts on navigation, and this must run once. */}
        <script dangerouslySetInnerHTML={{ __html: gtmBootstrapScript }} />
        <HeadContent />
      </head>
      <body>
        <noscript>
          <iframe
            src={gtmNoscriptSrc}
            height="0"
            width="0"
            style={{ display: 'none', visibility: 'hidden' }}
            title="Google Tag Manager"
          />
        </noscript>
        {children}
        <Scripts />
      </body>
    </html>
  )
}

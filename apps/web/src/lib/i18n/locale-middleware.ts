import type { AsyncLocalStorage } from 'node:async_hooks'

import { createMiddleware } from '@tanstack/react-start'
import { getRequest } from '@tanstack/react-start/server'

import { getRedirectOrigin } from '~/lib/request-origin'
import {
  baseLocale,
  getServerAsyncLocalStorage,
  overwriteServerAsyncLocalStorage,
  type Locale,
} from '~/paraglide/runtime.js'

interface LocaleStore {
  locale?: Locale
  origin?: string
}

let localeStoragePromise: Promise<AsyncLocalStorage<LocaleStore>> | undefined

/**
 * `node:async_hooks` must be imported lazily: `src/start.ts` registers this
 * middleware and is isomorphic, so anything this module evaluates at import
 * time also runs in the browser — where Vite replaces Node builtins with a
 * stub that throws on property access.
 */
function registerLocaleStorage(): Promise<AsyncLocalStorage<LocaleStore>> {
  localeStoragePromise ??= import('node:async_hooks').then(({ AsyncLocalStorage }) => {
    const storage = new AsyncLocalStorage<LocaleStore>()
    overwriteServerAsyncLocalStorage(storage)
    return storage
  })
  return localeStoragePromise
}

export const localeMiddleware = createMiddleware().server(async ({ next }) => {
  const pathname = new URL(getRequest().url).pathname
  if (pathname === '/healthz') {
    return next()
  }

  // Danish only for now (PLAT-740): ignore the cookie and Accept-Language.
  const origin = getRedirectOrigin()
  const storage = getServerAsyncLocalStorage() ?? (await registerLocaleStorage())
  return storage.run({ locale: baseLocale, origin }, () => next())
})

import { AsyncLocalStorage } from 'node:async_hooks'

/** `null` means this request has no access token, even if a cookie is still present. */
const accessTokenOverride = new AsyncLocalStorage<string | null>()

export function runWithAccessToken<T>(token: string | null, fn: () => T): T {
  return accessTokenOverride.run(token, fn)
}

export function hasAccessTokenOverride(): boolean {
  return accessTokenOverride.getStore() !== undefined
}

export function getAccessTokenOverride(): string | undefined {
  const stored = accessTokenOverride.getStore()
  if (stored === undefined) return undefined
  return stored ?? undefined
}

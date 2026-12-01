import { AsyncLocalStorage } from 'node:async_hooks'

import type { MeResponse } from '@finobo/api-contracts/generated/client'

const verifySessionCache = new AsyncLocalStorage<{ current?: Promise<MeResponse> }>()

export function runWithVerifySessionCache<T>(fn: () => T): T {
  return verifySessionCache.run({}, fn)
}

export function getOrLoadVerifiedSession(load: () => Promise<MeResponse>): Promise<MeResponse> {
  const store = verifySessionCache.getStore()
  if (!store) return load()
  if (!store.current) store.current = load()
  return store.current
}

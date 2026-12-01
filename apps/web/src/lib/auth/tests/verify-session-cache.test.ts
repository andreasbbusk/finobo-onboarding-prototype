import type { MeResponse } from '@finobo/api-contracts/generated/client'
import { describe, expect, it } from 'vitest'

import { getOrLoadVerifiedSession, runWithVerifySessionCache } from '../verify-session-cache'

const me: MeResponse = { user: { id: 'user-1', email: null } }

describe('getOrLoadVerifiedSession', () => {
  it('loads once per request when a cache store is active', async () => {
    let loads = 0
    await runWithVerifySessionCache(async () => {
      const load = async () => {
        loads += 1
        return me
      }
      const first = getOrLoadVerifiedSession(load)
      const second = getOrLoadVerifiedSession(load)
      await Promise.all([first, second])
      expect(loads).toBe(1)
    })
  })

  it('does not share a cache across requests', async () => {
    let loads = 0
    const load = async () => {
      loads += 1
      return me
    }
    await runWithVerifySessionCache(() => getOrLoadVerifiedSession(load))
    await runWithVerifySessionCache(() => getOrLoadVerifiedSession(load))
    expect(loads).toBe(2)
  })
})

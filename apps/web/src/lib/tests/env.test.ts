import { afterEach, describe, expect, it, vi } from 'vitest'

import { servesHttps } from '../env'

describe('servesHttps', () => {
  afterEach(() => {
    vi.unstubAllEnvs()
  })

  it.each([
    ['production', 'https://app.finobo.dk', true],
    ['production', undefined, true],
    ['production', 'HTTPS://app.finobo.dk', true],
    ['production', 'http://localhost:3100', false],
    ['production', 'HTTP://localhost:3100', false],
    ['development', 'https://app.finobo.dk', false],
  ])('NODE_ENV=%s, WEB_APP_URL=%s gives %s', (nodeEnv, webAppUrl, expected) => {
    vi.stubEnv('NODE_ENV', nodeEnv)
    vi.stubEnv('WEB_APP_URL', webAppUrl)
    expect(servesHttps()).toBe(expected)
  })
})

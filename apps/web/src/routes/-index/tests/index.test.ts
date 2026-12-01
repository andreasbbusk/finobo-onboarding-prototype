import { describe, expect, it } from 'vitest'

import { getRedirectTo } from '~/test/redirect'

import { Route } from '../../index'

describe('/', () => {
  it('sends every visitor to onboarding with the campaign tags', () => {
    const beforeLoad = Route.options.beforeLoad as unknown as (context: { search: object }) => void
    let thrown: unknown
    try {
      beforeLoad({ search: { utm_source: 'x', gclid: 'y' } })
    } catch (error) {
      thrown = error
    }

    expect(getRedirectTo(thrown)).toBe('/onboarding')
    expect(thrown).toMatchObject({ options: { search: { utm_source: 'x', gclid: 'y' } } })
  })
})

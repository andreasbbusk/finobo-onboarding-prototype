import { afterEach, describe, expect, it, vi } from 'vitest'

import { glideToTop } from '../lib/glide-to-top'

function stubWindow(scrollY: number) {
  const page = Object.assign(new EventTarget(), {
    scrollY,
    scrollTo: vi.fn(),
    matchMedia: () => ({ matches: false }),
  })
  vi.stubGlobal('window', page)
  return page
}

afterEach(() => vi.unstubAllGlobals())

describe('glideToTop', () => {
  it('lets go of the scroll as soon as the user touches the page', async () => {
    const page = stubWindow(600)
    const glide = glideToTop()
    page.dispatchEvent(new Event('pointerdown'))
    await expect(glide).resolves.toBeUndefined()
  })

  it('resolves at once when the page is already at the top', async () => {
    const page = stubWindow(0)
    await glideToTop()
    expect(page.scrollTo).not.toHaveBeenCalled()
  })
})

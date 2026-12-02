import { settle } from '@finobo/ui'
import { animate } from 'motion/react'

/** Resolves once at the top, or as soon as the user takes the scroll back. */
export async function glideToTop() {
  if (window.scrollY === 0) return
  if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) return window.scrollTo(0, 0)
  const listening = new AbortController()
  await new Promise<void>((resolve) => {
    const glide = animate(window.scrollY, 0, {
      ...settle,
      onUpdate: (y) => window.scrollTo(0, y),
      onComplete: resolve,
    })
    // The glide writes the scroll every frame, so a finger or wheel on the page would be fought.
    const stop = () => {
      glide.stop()
      resolve()
    }
    const options = { once: true, passive: true, signal: listening.signal }
    window.addEventListener('pointerdown', stop, options)
    window.addEventListener('wheel', stop, options)
  })
  listening.abort()
}

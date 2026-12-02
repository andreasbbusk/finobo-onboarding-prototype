import { settle } from '@finobo/ui'
import { animate } from 'motion/react'
import { useLayoutEffect, useRef } from 'react'

import { prefersReducedMotion } from '../lib/fade'

/**
 * Glides an element from its old height to its new one when `key` changes, so what sits under it
 * (the footer, the back link, the page's own footer) follows instead of jumping. Opening from or
 * closing to nothing is left to the layout, which changes at the same moment.
 */
export function useGlideHeight<T extends HTMLElement>(key: string | null) {
  const ref = useRef<T>(null)
  const height = useRef(0)

  useLayoutEffect(() => {
    const element = ref.current
    if (!element) return
    const watch = new ResizeObserver(([entry]) => {
      height.current = entry?.borderBoxSize[0]?.blockSize ?? 0
    })
    watch.observe(element)
    return () => watch.disconnect()
  }, [])

  // Runs in the commit that changed the content, before the observer has seen the new height.
  useLayoutEffect(() => {
    const element = ref.current
    const from = height.current
    const to = element?.offsetHeight ?? 0
    if (!element || prefersReducedMotion() || from === 0 || to === 0 || Math.abs(from - to) < 2)
      return
    // animate() writes its first value a frame late; without this the new height shows for one frame.
    element.style.overflow = 'hidden'
    element.style.height = `${from}px`
    void animate(element, { height: [from, to] }, settle).then(() => {
      element.style.height = ''
      element.style.overflow = ''
    })
  }, [key])

  return ref
}

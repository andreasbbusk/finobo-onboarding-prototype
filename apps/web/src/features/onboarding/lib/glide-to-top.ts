import { settle } from '@finobo/ui'
import { animate } from 'motion/react'

export async function glideToTop() {
  if (window.scrollY === 0) return
  if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) return window.scrollTo(0, 0)
  await animate(window.scrollY, 0, { ...settle, onUpdate: (y) => window.scrollTo(0, y) })
}

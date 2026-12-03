import { enter, softExit } from '@finobo/ui'
import { animate } from 'motion/react'

/** Plain animate() calls ignore the MotionConfig at the root, so each checks this itself. */
export function prefersReducedMotion() {
  return window.matchMedia('(prefers-reduced-motion: reduce)').matches
}

/**
 * The one out/in used wherever a swap commits between two states: fade what leaves, commit, then
 * `fadeBack`. Parts that outlive the swap light up again; new ones fade themselves in.
 */
export function fadeOut(parts: Element[], extra: Record<string, number> = {}) {
  return Promise.all(parts.map((part) => animate(part, { opacity: 0, ...extra }, softExit)))
}

export function fadeBack(parts: Element[]) {
  for (const part of parts) if (part.isConnected) void animate(part, { opacity: 1, y: 0 }, enter)
}

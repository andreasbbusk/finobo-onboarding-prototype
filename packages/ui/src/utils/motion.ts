import type { Transition, Variants } from 'motion/react'

// For an entrance that settles in place; Motion's own easeOut is too weak for it.
// The CSS side's copy is --ease-out-strong in @finobo/tokens; change both together.
export const easeOutStrong = [0.23, 1, 0.32, 1] as const

export const settle: Transition = { type: 'spring', duration: 0.3, bounce: 0 }

export const softExit: Transition = { duration: 0.15, ease: easeOutStrong }

// The CSS side's copy is --duration-enter in @finobo/tokens. Change both together.
export const enter: Transition = { duration: 0.22, ease: easeOutStrong }

// No blur on the two below: they move whole steps and cards, and a filter over a screenful costs every frame on a phone.
export const riseIn: Variants = {
  hidden: { opacity: 0, y: 8 },
  visible: { opacity: 1, y: 0, transition: enter },
  exit: { opacity: 0, y: -4, transition: softExit },
}

export const swapInPlace: Variants = {
  hidden: { opacity: 0 },
  visible: { opacity: 1, transition: { duration: 0.2, ease: easeOutStrong } },
  exit: { opacity: 0, transition: softExit },
}

export const expand: Variants = {
  hidden: { height: 0, opacity: 0 },
  visible: { height: 'auto', opacity: 1, transition: settle },
  exit: { height: 0, opacity: 0, transition: softExit },
}

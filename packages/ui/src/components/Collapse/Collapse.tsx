import { AnimatePresence, motion } from 'motion/react'
import type { ReactNode } from 'react'
import { expand } from '../../utils/motion'

/**
 * The one way something grows in and folds away in the flow, so what is under it glides
 * instead of jumping. Put the gap to the neighbour inside (padding), so it grows with the content.
 */
export function Collapse({
  show,
  className,
  children,
}: {
  show: boolean
  className?: string
  children: ReactNode
}) {
  return (
    <AnimatePresence initial={false}>
      {show ? (
        <motion.div
          initial="hidden"
          animate="visible"
          exit="exit"
          variants={expand}
          // Clips the height animation; a ring that overflows needs a bleed from the caller.
          className={className ? `overflow-hidden ${className}` : 'overflow-hidden'}
        >
          {children}
        </motion.div>
      ) : null}
    </AnimatePresence>
  )
}

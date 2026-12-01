import { AnimatePresence, motion, type Transition } from 'motion/react'
import type * as React from 'react'
import { cn } from '../../utils/cn'
import { softExit } from '../../utils/motion'

const spring: Transition = { type: 'spring', duration: 0.25, bounce: 0 }

type SegmentState = 'done' | 'current' | 'upcoming'

const segmentClass: Record<SegmentState, string> = {
  done: 'bg-success',
  current: 'bg-ink',
  upcoming: 'bg-ink/12',
}

function segmentState(step: number, current: number): SegmentState {
  if (step < current) return 'done'
  if (step === current) return 'current'
  return 'upcoming'
}

export interface StepProgressProps extends React.HTMLAttributes<HTMLDivElement> {
  current: number
  total: number
  /** Visible count or completion text, localized by the caller, for example "3 af 7". */
  label: string
  'aria-label': string
}

function StepProgress({ className, current, total, label, ...props }: StepProgressProps) {
  if (total < 1) return null
  const isComplete = current > total

  return (
    <div
      {...props}
      role="progressbar"
      aria-valuenow={Math.min(current, total)}
      aria-valuemin={1}
      aria-valuemax={total}
      aria-valuetext={label}
      className={cn('relative flex w-full items-center gap-3', className)}
    >
      <div aria-hidden="true" className="flex min-w-0 flex-1 gap-1">
        {Array.from({ length: total }, (_, index) => {
          const step = index + 1
          const state = segmentState(step, current)
          return (
            <motion.span
              key={step}
              layout="size"
              transition={spring}
              data-state={state}
              className={cn(
                'h-1 flex-1 rounded-xs transition-colors duration-150 motion-reduce:transition-none',
                segmentClass[state],
              )}
            />
          )
        })}
      </div>
      <AnimatePresence mode="popLayout" initial={false}>
        <motion.span
          key={label}
          aria-hidden="true"
          initial={{ opacity: 0 }}
          animate={{ opacity: 1 }}
          exit={{ opacity: 0 }}
          transition={softExit}
          className={cn(
            'shrink-0 whitespace-nowrap text-sm font-medium leading-5 tabular-nums',
            isComplete ? 'text-success' : 'text-ink-muted',
          )}
        >
          {label}
        </motion.span>
      </AnimatePresence>
    </div>
  )
}

export { StepProgress }

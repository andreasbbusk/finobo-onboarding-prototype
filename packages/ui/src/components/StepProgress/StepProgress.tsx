import { AnimatePresence, motion } from 'motion/react'
import type * as React from 'react'
import { cn } from '../../utils/cn'
import { softExit } from '../../utils/motion'

type SegmentState = 'done' | 'current' | 'upcoming'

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
  /** Puts this text above the bar on the left and the label on the right, instead of the label beside the bar. Decorative: a progressbar's children are not read, so the page names the step itself. */
  title?: string
  'aria-label': string
}

function StepProgress({ className, current, total, label, title, ...props }: StepProgressProps) {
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
      className={cn(
        'relative flex w-full items-center gap-3',
        // Title and label share the first row; the bar spans the second.
        title && 'grid grid-cols-[minmax(0,1fr)_auto] gap-x-3 gap-y-2.5',
        className,
      )}
    >
      {title && (
        <AnimatePresence mode="popLayout" initial={false}>
          <motion.span
            key={title}
            aria-hidden="true"
            initial={{ opacity: 0 }}
            animate={{ opacity: 1 }}
            exit={{ opacity: 0 }}
            transition={softExit}
            className="col-start-1 row-start-1 min-w-0 text-sm font-semibold leading-5"
          >
            {title}
          </motion.span>
        </AnimatePresence>
      )}
      <div
        aria-hidden="true"
        className={cn('flex min-w-0 flex-1 gap-1', title && 'col-span-2 row-start-2')}
      >
        {Array.from({ length: total }, (_, index) => {
          const step = index + 1
          const state = segmentState(step, current)
          return (
            <span
              key={step}
              data-state={state}
              className="bg-ink/12 relative h-1 flex-1 overflow-hidden rounded-xs"
            >
              {/* An upcoming segment's fill is scaled to nothing, so reaching it fills it from the left. */}
              <span
                className={cn(
                  'absolute inset-0 origin-left scale-x-0 transition-[scale,background-color] duration-250 ease-out-strong motion-reduce:transition-none',
                  state !== 'upcoming' && 'scale-x-100',
                  state === 'done' ? 'bg-success' : 'bg-ink',
                )}
              />
            </span>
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
            title && 'col-start-2 row-start-1',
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

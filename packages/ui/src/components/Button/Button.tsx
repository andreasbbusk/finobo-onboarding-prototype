import { Button as ButtonPrimitive } from '@base-ui/react/button'
import { cva, type VariantProps } from 'class-variance-authority'
import { AnimatePresence, motion, useIsPresent, useReducedMotion } from 'motion/react'
import { cn, type StringClassName } from '../../utils/cn'
import { settle } from '../../utils/motion'
import {
  PENDING_DELAY_MS,
  PENDING_MIN_SHOWN_MS,
  useDelayed,
  useHeld,
} from '../../utils/use-delayed'
import { Spinner } from '../Spinner/Spinner'

const buttonClasses = cva(
  // Base: pill shape, Montserrat Semibold 600, white text on primary, min touch target
  [
    // PendingSpinner's -0.5rem margin cancels this gap while its slot is closed; change both together.
    'inline-flex items-center justify-center gap-2',
    'rounded-pill font-body font-semibold text-sm',
    'px-6 py-2.5 min-h-touch',
    'whitespace-nowrap select-none cursor-pointer',
    // Opacity eases too, so a pending button doesn't snap from its dimmed state when the call ends.
    'transition-[color,background-color,border-color,scale,opacity] duration-150 ease-out',
    'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
    'disabled:pointer-events-none disabled:opacity-50',
    'aria-disabled:pointer-events-none aria-disabled:opacity-50',
  ],
  {
    variants: {
      variant: {
        /**
         * Primary = Action Coral CTA. Text MUST be white.
         * One coral action per interactive view. Numbers never wear coral.
         */
        primary:
          'bg-primary text-primary-foreground hover:bg-primary-hover active:bg-primary-active',
        /**
         * Destructive actions. Outline with a red label, never a solid red fill —
         * the same shape as a destructive Alert. Never coral.
         */
        destructive:
          'border border-destructive bg-transparent text-destructive hover:bg-destructive/8 hover:border-destructive-hover hover:text-destructive-hover active:bg-destructive/14 active:border-destructive-active active:text-destructive-active',
        /**
         * Secondary = Ink. Neutral, dense UI actions and selected fills.
         */
        secondary:
          'bg-secondary text-secondary-foreground hover:bg-secondary-hover active:bg-secondary-active',
        /**
         * Outline = transparent with border. Paired with dark blue text.
         * Hover darkens the border and adds a light fill for a visible state change.
         */
        outline:
          'border border-border bg-transparent text-foreground hover:border-secondary/50 hover:bg-secondary/8 active:bg-secondary/14',
        /**
         * Link = ink text action. The underline is always on, because touch has no hover;
         * hover only darkens it. Coral stays with the primary action.
         */
        link: 'rounded-sm bg-transparent text-foreground whitespace-normal underline decoration-current/40 decoration-1 underline-offset-[3px] hover:decoration-current',
      },
      size: {
        sm: 'px-4 py-1.5 text-xs min-h-9',
        md: 'px-6 py-2.5 text-sm min-h-touch',
        lg: 'px-8 py-3 text-base min-h-12',
        icon: 'h-touch w-touch p-0 px-0',
      },
    },
    compoundVariants: [
      // Press feedback for the shaped buttons; a text link only darkens. The transition lets a quick tap spring back.
      {
        variant: ['primary', 'destructive', 'secondary', 'outline'],
        className: 'motion-safe:active:scale-[0.96]',
      },
      // A link keeps the touch height on every screen but no side padding, so its text lines up with the content around it.
      // The centred ::after widens the hit area to the touch width under a short label ("Ret") without moving the text.
      {
        variant: 'link',
        size: ['sm', 'md', 'lg'],
        className:
          'px-0 py-0 min-h-touch relative after:absolute after:inset-y-0 after:left-1/2 after:w-full after:min-w-touch after:-translate-x-1/2',
      },
    ],
    defaultVariants: {
      variant: 'primary',
      size: 'md',
    },
  },
)

// The slot grows from nothing, and its negative margin cancels the button's gap-2, so the label slides aside instead of jumping.
const spinnerHidden = { width: 0, marginInlineEnd: '-0.5rem', opacity: 0, scale: 0.5 }
const spinnerShown = { width: 'auto', marginInlineEnd: '0rem', opacity: 1, scale: 1 }

function PendingSpinner({ pending, label }: { pending: boolean; label?: string }) {
  const spinning = useHeld(useDelayed(pending, PENDING_DELAY_MS), PENDING_MIN_SHOWN_MS)
  // MotionConfig's reducedMotion only stops transforms, so width, margin and opacity are cut here too.
  const reduceMotion = useReducedMotion()
  return (
    <AnimatePresence initial={false}>
      {spinning && (
        <motion.span
          className="inline-flex shrink-0 items-center justify-center"
          initial={spinnerHidden}
          animate={spinnerShown}
          exit={spinnerHidden}
          transition={reduceMotion ? { duration: 0 } : settle}
        >
          <SpinnerRing pending={pending} label={label} />
        </motion.span>
      )}
    </AnimatePresence>
  )
}

/** Out of the button's name once the call ends, though the ring stays through its hold and exit. */
function SpinnerRing({ pending, label }: { pending: boolean; label?: string }) {
  // A slow call ends after the hold, so the exiting copy never re-renders with pending false; presence covers that case.
  const present = useIsPresent()
  return <Spinner size="sm" label={label} aria-hidden={pending && present ? undefined : true} />
}

/** Merged, so a variant's or caller's class beats the base and size class it conflicts with on anchors too. */
function buttonVariants(props?: Parameters<typeof buttonClasses>[0]) {
  return cn(buttonClasses(props))
}

type ButtonProps = StringClassName<ButtonPrimitive.Props> &
  VariantProps<typeof buttonClasses> & {
    pending?: boolean
    /** What a screen reader hears while pending, in the page's language: the spinner alone says nothing. */
    pendingLabel?: string
  }

function Button({
  className,
  variant,
  size,
  pending,
  pendingLabel,
  disabled,
  children,
  ...props
}: ButtonProps) {
  return (
    <ButtonPrimitive
      className={cn(buttonVariants({ variant, size }), className)}
      disabled={disabled || pending}
      aria-busy={pending || undefined}
      {...props}
    >
      {/* Only a button that can wait pays for the spinner's hooks and Motion; most buttons never do. */}
      {pending !== undefined && <PendingSpinner pending={pending} label={pendingLabel} />}
      {children}
    </ButtonPrimitive>
  )
}

export { Button, buttonVariants }
export type { ButtonProps }

import { Checkbox as CheckboxPrimitive } from '@base-ui/react/checkbox'
import { cn, type StringClassName } from '../../utils/cn'

function Checkbox({ className, ...props }: StringClassName<CheckboxPrimitive.Root.Props>) {
  return (
    <CheckboxPrimitive.Root
      className={cn(
        'peer flex h-5 w-5 shrink-0 cursor-pointer items-center justify-center rounded-md border border-input bg-card',
        // The ::after is a centred 44px hit area around the 20px box; an inset would start inside the border and fall short.
        'relative after:absolute after:top-1/2 after:left-1/2 after:size-touch after:-translate-1/2',
        'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
        'disabled:cursor-not-allowed disabled:opacity-50',
        'data-disabled:cursor-not-allowed data-disabled:opacity-50',
        'aria-invalid:border-destructive aria-invalid:focus-visible:ring-destructive',
        'data-checked:bg-primary data-checked:border-primary data-checked:text-primary-foreground',
        'data-checked:transition-colors data-checked:duration-100 data-checked:ease-out motion-reduce:transition-none',
        className,
      )}
      {...props}
    >
      {/* Kept mounted so the tick has a drawn-out state to transition from; unchecking snaps back. */}
      <CheckboxPrimitive.Indicator
        keepMounted
        className="flex items-center justify-center text-current"
      >
        <svg className="h-3.5 w-3.5" viewBox="0 0 12 12" fill="none" aria-hidden="true">
          <path
            d="M2 6l3 3 5-5"
            pathLength={1}
            strokeDasharray={1}
            strokeDashoffset={1}
            className="in-data-checked:transition-[stroke-dashoffset] in-data-checked:delay-75 in-data-checked:duration-250 in-data-checked:ease-[cubic-bezier(0.23,1,0.32,1)] in-data-checked:[stroke-dashoffset:0] in-data-indeterminate:[stroke-dashoffset:0] motion-reduce:transition-none"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinecap="round"
            strokeLinejoin="round"
          />
        </svg>
      </CheckboxPrimitive.Indicator>
    </CheckboxPrimitive.Root>
  )
}

export { Checkbox }

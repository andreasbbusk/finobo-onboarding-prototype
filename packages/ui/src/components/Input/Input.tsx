import { Input as BaseInput } from '@base-ui/react/input'
import * as React from 'react'
import { cn } from '../../utils/cn'

export interface InputProps extends React.InputHTMLAttributes<HTMLInputElement> {
  /** Rendered inside the input on the left side (icon or adornment). */
  startAdornment?: React.ReactNode
  /** Rendered inside the input on the right side (icon or adornment). */
  endAdornment?: React.ReactNode
  /** Marks the input invalid outside a FormField. Inside one, `FormField invalid` does it. */
  hasError?: boolean
}

/**
 * A Base UI field control: inside a FormField it is labelled and described by the field's parts.
 * Text is 16px at every width: iOS Safari zooms the page when a focused field is smaller.
 */
const Input = React.forwardRef<HTMLInputElement, InputProps>(
  ({ className, startAdornment, endAdornment, hasError, type, onKeyDown, ...props }, ref) => {
    const input = (
      <BaseInput
        ref={ref}
        type={type}
        className={cn(
          'flex h-touch w-full rounded-2xl border border-input bg-card px-3 py-2 text-body text-foreground',
          'font-medium placeholder:font-normal placeholder:text-placeholder',
          'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
          'disabled:cursor-not-allowed disabled:opacity-50',
          'aria-invalid:border-destructive aria-invalid:focus-visible:ring-destructive',
          startAdornment && 'pl-9',
          endAdornment && 'pr-9',
          className,
        )}
        aria-invalid={hasError || undefined}
        {...props}
        onKeyDown={(event) => {
          onKeyDown?.(event)
          // Base UI checks native validity on Enter, and only for an <input>. The app's own
          // validation, through `FormField invalid` or `hasError`, is the only thing that marks
          // the input invalid. This sits here rather than in FormField: Field.Root has no switch
          // for native validation, and an Input outside a FormField does the same check.
          if (event.key === 'Enter') event.preventBaseUIHandler()
        }}
      />
    )

    if (!startAdornment && !endAdornment) return input

    return (
      <div className="relative flex items-center">
        {startAdornment && (
          <span className="pointer-events-none absolute left-3 flex items-center text-muted-foreground">
            {startAdornment}
          </span>
        )}
        {input}
        {endAdornment && (
          <span className="pointer-events-none absolute right-3 flex items-center text-muted-foreground">
            {endAdornment}
          </span>
        )}
      </div>
    )
  },
)
Input.displayName = 'Input'

export { Input }

import { cva, type VariantProps } from 'class-variance-authority'
import type * as React from 'react'
import { cn } from '../../utils/cn'

const spinnerVariants = cva(
  'animate-spin rounded-pill border-2 border-current border-t-transparent',
  {
    variants: {
      size: {
        sm: 'h-4 w-4',
        md: 'h-6 w-6',
        lg: 'h-8 w-8',
      },
    },
    defaultVariants: { size: 'md' },
  },
)

export interface SpinnerProps
  extends React.HTMLAttributes<HTMLSpanElement>, VariantProps<typeof spinnerVariants> {
  label?: string
}

function Spinner({ className, size, label = 'Loading…', ...props }: SpinnerProps) {
  return (
    <span role="status" className="inline-flex" {...props}>
      <span className={cn(spinnerVariants({ size }), className)} />
      <span className="sr-only">{label}</span>
    </span>
  )
}

export { Spinner }

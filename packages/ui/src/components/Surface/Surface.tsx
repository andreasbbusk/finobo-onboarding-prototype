import { cva, type VariantProps } from 'class-variance-authority'
import * as React from 'react'
import { cn } from '../../utils/cn'

const surfaceVariants = cva('rounded-2xl', {
  variants: {
    variant: {
      /** White surface — default for most content blocks. */
      default: 'bg-card text-card-foreground shadow-card',
      /** Muted/beige surface — for secondary areas or sidebars. */
      muted: 'bg-muted text-muted-foreground',
      /** Dark blue surface — for dense UI areas or hero sections. */
      dark: 'bg-secondary text-secondary-foreground',
    },
    padding: {
      none: '',
      sm: 'p-4',
      md: 'p-6',
      lg: 'p-8',
      xl: 'p-10',
    },
  },
  defaultVariants: {
    variant: 'default',
    padding: 'lg',
  },
})

export interface SurfaceProps
  extends React.HTMLAttributes<HTMLDivElement>, VariantProps<typeof surfaceVariants> {}

const Surface = React.forwardRef<HTMLDivElement, SurfaceProps>(
  ({ className, variant, padding, ...props }, ref) => (
    <div ref={ref} className={cn(surfaceVariants({ variant, padding }), className)} {...props} />
  ),
)
Surface.displayName = 'Surface'

export { Surface, surfaceVariants }

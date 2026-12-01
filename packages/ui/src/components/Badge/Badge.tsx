import { cva, type VariantProps } from 'class-variance-authority'
import type * as React from 'react'
import { cn } from '../../utils/cn'

/**
 * Badge — pill-shaped label.
 * Brand rules: pill shape (border-radius: 9999px), no all-caps, generous horizontal padding.
 */
const badgeVariants = cva(
  'inline-flex items-center rounded-pill px-4 py-2 text-xs font-semibold transition-colors',
  {
    variants: {
      variant: {
        /** Default: ink with white text — for neutral context markers. */
        default: 'bg-secondary text-secondary-foreground',
        /** Primary: Action Coral with white text. The ask, not success. */
        primary: 'bg-primary text-primary-foreground',
        /** Destructive: negative and danger. Never coral. */
        destructive: 'bg-destructive text-destructive-foreground',
        /** Success: sage, done. White text. Never the CTA. */
        success: 'bg-success text-success-foreground',
        /** Muted: white surface with control-grey text. */
        muted: 'bg-muted text-muted-foreground',
      },
    },
    defaultVariants: {
      variant: 'default',
    },
  },
)

export interface BadgeProps
  extends React.HTMLAttributes<HTMLSpanElement>, VariantProps<typeof badgeVariants> {}

function Badge({ className, variant, ...props }: BadgeProps) {
  return <span className={cn(badgeVariants({ variant }), className)} {...props} />
}

export { Badge, badgeVariants }

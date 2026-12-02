import { Button as ButtonPrimitive } from '@base-ui/react/button'
import { cva, type VariantProps } from 'class-variance-authority'
import { cn, type StringClassName } from '../../utils/cn'

const iconButtonVariants = cva(
  [
    'inline-flex items-center justify-center rounded-pill cursor-pointer',
    'bg-transparent text-foreground hover:bg-secondary/8 active:bg-secondary/14',
    // The same press as Button's shaped variants, so every pressable answers a tap alike.
    'transition-[color,background-color,border-color,scale] duration-150 ease-out press',
    'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
    'disabled:pointer-events-none disabled:opacity-50',
    'aria-disabled:pointer-events-none aria-disabled:opacity-50',
  ],
  {
    variants: {
      variant: {
        primary:
          'bg-primary text-primary-foreground hover:bg-primary-hover active:bg-primary-active',
        /** Outline with a red glyph, matching Button's destructive variant. */
        destructive:
          'border border-destructive bg-transparent text-destructive hover:bg-destructive/8 hover:border-destructive-hover hover:text-destructive-hover active:bg-destructive/14 active:border-destructive-active active:text-destructive-active',
        secondary:
          'bg-secondary text-secondary-foreground hover:bg-secondary-hover active:bg-secondary-active',
        outline:
          'border border-border bg-transparent text-foreground hover:border-secondary/50 hover:bg-secondary/8 active:bg-secondary/14',
      },
      size: {
        sm: 'h-8 w-8',
        md: 'h-touch w-touch',
        lg: 'h-12 w-12',
      },
    },
    defaultVariants: {
      size: 'md',
    },
  },
)

type IconButtonProps = StringClassName<ButtonPrimitive.Props> &
  VariantProps<typeof iconButtonVariants> & {
    /** Required for screen readers when no visible label is present. */
    'aria-label': string
  }

function IconButton({ className, variant, size, ...props }: IconButtonProps) {
  return (
    <ButtonPrimitive className={cn(iconButtonVariants({ variant, size }), className)} {...props} />
  )
}

export { IconButton, iconButtonVariants }
export type { IconButtonProps }

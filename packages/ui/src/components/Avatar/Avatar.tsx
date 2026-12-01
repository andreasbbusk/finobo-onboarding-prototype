import { Avatar as AvatarPrimitive } from '@base-ui/react/avatar'
import { cva, type VariantProps } from 'class-variance-authority'
import { cn, type StringClassName } from '../../utils/cn'

/**
 * Avatar — a round picture of a person, falling back to their initial.
 * The size lives on the root so the fallback's type scales with it.
 */
const avatarVariants = cva('relative flex shrink-0 overflow-hidden rounded-pill select-none', {
  variants: {
    size: {
      sm: 'size-8 text-sm',
      md: 'size-10 text-base',
    },
  },
  defaultVariants: {
    size: 'sm',
  },
})

type AvatarProps = StringClassName<AvatarPrimitive.Root.Props> & VariantProps<typeof avatarVariants>

function Avatar({ className, size, ...props }: AvatarProps) {
  return (
    <AvatarPrimitive.Root
      data-slot="avatar"
      className={cn(avatarVariants({ size }), className)}
      {...props}
    />
  )
}

function AvatarImage({ className, ...props }: StringClassName<AvatarPrimitive.Image.Props>) {
  return (
    <AvatarPrimitive.Image
      data-slot="avatar-image"
      className={cn('aspect-square size-full object-cover', className)}
      {...props}
    />
  )
}

function AvatarFallback({ className, ...props }: StringClassName<AvatarPrimitive.Fallback.Props>) {
  return (
    <AvatarPrimitive.Fallback
      data-slot="avatar-fallback"
      className={cn(
        'flex size-full items-center justify-center bg-primary font-bold text-primary-foreground',
        className,
      )}
      {...props}
    />
  )
}

export { Avatar, AvatarFallback, AvatarImage, avatarVariants }
export type { AvatarProps }

import * as React from 'react'
import { cn } from '../../utils/cn'

/** Key-value presentation primitive (description list). */

const DescriptionList = React.forwardRef<HTMLDListElement, React.HTMLAttributes<HTMLDListElement>>(
  ({ className, ...props }, ref) => (
    <dl ref={ref} className={cn('divide-y divide-border', className)} {...props} />
  ),
)
DescriptionList.displayName = 'DescriptionList'

const DescriptionItem = React.forwardRef<HTMLDivElement, React.HTMLAttributes<HTMLDivElement>>(
  ({ className, ...props }, ref) => (
    <div
      ref={ref}
      className={cn('flex flex-col gap-1 py-3 sm:flex-row sm:gap-4', className)}
      {...props}
    />
  ),
)
DescriptionItem.displayName = 'DescriptionItem'

const DescriptionTerm = React.forwardRef<HTMLElement, React.HTMLAttributes<HTMLElement>>(
  ({ className, ...props }, ref) => (
    <dt
      ref={ref}
      className={cn('text-sm font-semibold text-muted-foreground sm:w-40 sm:shrink-0', className)}
      {...props}
    />
  ),
)
DescriptionTerm.displayName = 'DescriptionTerm'

const DescriptionDetail = React.forwardRef<HTMLElement, React.HTMLAttributes<HTMLElement>>(
  ({ className, ...props }, ref) => (
    <dd ref={ref} className={cn('text-sm text-foreground', className)} {...props} />
  ),
)
DescriptionDetail.displayName = 'DescriptionDetail'

export { DescriptionDetail, DescriptionItem, DescriptionList, DescriptionTerm }

import { Select as SelectPrimitive } from '@base-ui/react/select'
import { Children, isValidElement, type ReactNode } from 'react'
import { cn, type StringClassName } from '../../utils/cn'
import { popupMotion } from '../../utils/overlay-motion'

function Select<Value, Multiple extends boolean | undefined = false>({
  children,
  items,
  ...props
}: StringClassName<SelectPrimitive.Root.Props<Value, Multiple>>) {
  return (
    <SelectPrimitive.Root items={items ?? itemsFromNodes(children)} {...props}>
      {children}
    </SelectPrimitive.Root>
  )
}
const SelectGroup = SelectPrimitive.Group
const SelectValue = SelectPrimitive.Value

function placeholderFromSelectValue(children: ReactNode): string | undefined {
  let placeholder: string | undefined
  Children.forEach(children, (child) => {
    if (!isValidElement(child)) return
    const childPlaceholder = (child.props as { placeholder?: unknown }).placeholder
    if (typeof childPlaceholder === 'string' && childPlaceholder.length > 0) {
      placeholder = childPlaceholder
    }
  })
  return placeholder
}

function SelectTrigger({
  className,
  children,
  hasError,
  ...props
}: StringClassName<SelectPrimitive.Trigger.Props> & { hasError?: boolean }) {
  const inferredName =
    props['aria-label'] ??
    (props.id || props['aria-labelledby'] ? undefined : placeholderFromSelectValue(children))

  return (
    <SelectPrimitive.Trigger
      className={cn(
        'flex h-touch w-full cursor-pointer items-center justify-between rounded-2xl border border-input bg-card px-3 py-2',
        // Base UI sets data-placeholder on the trigger while nothing is selected; placeholder: never matches a button.
        'text-body font-medium text-foreground data-placeholder:font-normal data-placeholder:text-placeholder',
        'focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2',
        'disabled:cursor-not-allowed disabled:opacity-50',
        'data-disabled:cursor-not-allowed data-disabled:opacity-50',
        // The icon is a span too. Truncate only the value, or the chevron sits in the text.
        'gap-2 [&>span:first-child]:min-w-0 [&>span:first-child]:flex-1 [&>span:first-child]:truncate',
        hasError && 'border-destructive focus:ring-destructive',
        className,
      )}
      aria-invalid={hasError || undefined}
      aria-autocomplete="none"
      {...props}
      aria-label={inferredName}
    >
      {children}
      <SelectPrimitive.Icon className="shrink-0">
        <svg
          className="h-4 w-4 shrink-0 text-muted-foreground"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          strokeWidth="2"
          aria-hidden="true"
        >
          <path d="M6 9l6 6 6-6" strokeLinecap="round" strokeLinejoin="round" />
        </svg>
      </SelectPrimitive.Icon>
    </SelectPrimitive.Trigger>
  )
}

function Chevron({ direction }: { direction: 'up' | 'down' }) {
  return (
    <svg
      className="h-4 w-4"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      aria-hidden="true"
    >
      <path
        d={direction === 'up' ? 'M18 15l-6-6-6 6' : 'M6 9l6 6 6-6'}
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </svg>
  )
}

type PositionerProps = Pick<
  SelectPrimitive.Positioner.Props,
  'align' | 'alignOffset' | 'side' | 'sideOffset' | 'alignItemWithTrigger'
>

function SelectContent({
  className,
  children,
  alignItemWithTrigger = false,
  sideOffset = 4,
  align,
  alignOffset,
  side,
  ...props
}: StringClassName<SelectPrimitive.Popup.Props> & PositionerProps) {
  return (
    <SelectPrimitive.Portal>
      <SelectPrimitive.Positioner
        align={align}
        alignOffset={alignOffset}
        side={side}
        sideOffset={sideOffset}
        alignItemWithTrigger={alignItemWithTrigger}
        // The positioner is the portal's stacking context, so the popup's own z-50 cannot lift it.
        className="z-50"
      >
        <SelectPrimitive.Popup
          className={cn(
            'relative isolate z-50 flex min-w-32 max-w-(--available-width) flex-col overflow-hidden rounded-2xl border border-border bg-card shadow-card',
            // At most 24rem, and never taller than the room Base UI measured, so a long list scrolls inside.
            'max-h-[min(var(--available-height),24rem)]',
            'origin-(--transform-origin)',
            popupMotion,
            // A list opens at full size: only the fade and the short slide from the trigger.
            'data-starting-style:scale-100 data-ending-style:scale-100',
            !alignItemWithTrigger &&
              'data-[side=bottom]:data-starting-style:translate-y-1 data-[side=top]:data-starting-style:-translate-y-1',
            className,
          )}
          {...props}
        >
          <SelectPrimitive.ScrollUpArrow className="top-0 z-10 flex w-full cursor-pointer items-center justify-center bg-card py-1">
            <Chevron direction="up" />
          </SelectPrimitive.ScrollUpArrow>
          <SelectPrimitive.List
            className={cn(
              // Keeps an item scrolled into view clear of the scroll arrows.
              'min-h-0 scroll-py-8 overflow-y-auto p-1',
              '[&>*]:rounded-sm [&>:first-child]:rounded-t-xl [&>:last-child]:rounded-b-xl',
              !alignItemWithTrigger && 'w-(--anchor-width) min-w-(--anchor-width)',
            )}
          >
            {children}
          </SelectPrimitive.List>
          <SelectPrimitive.ScrollDownArrow className="bottom-0 z-10 flex w-full cursor-pointer items-center justify-center bg-card py-1">
            <Chevron direction="down" />
          </SelectPrimitive.ScrollDownArrow>
        </SelectPrimitive.Popup>
      </SelectPrimitive.Positioner>
    </SelectPrimitive.Portal>
  )
}

function SelectLabel({ className, ...props }: StringClassName<SelectPrimitive.GroupLabel.Props>) {
  return (
    <SelectPrimitive.GroupLabel
      className={cn('py-1.5 pr-2 pl-8 text-xs font-semibold text-muted-foreground', className)}
      {...props}
    />
  )
}

function SelectItem({
  className,
  children,
  ...props
}: StringClassName<SelectPrimitive.Item.Props>) {
  return (
    <SelectPrimitive.Item
      className={cn(
        'relative flex w-full cursor-pointer items-center rounded-sm py-1.5 pr-2 pl-8 text-sm text-foreground outline-none select-none',
        'first:rounded-t-xl last:rounded-b-xl',
        'focus:bg-accent focus:text-accent-foreground',
        'data-highlighted:bg-accent data-highlighted:text-accent-foreground',
        'data-disabled:pointer-events-none data-disabled:opacity-50',
        className,
      )}
      {...props}
    >
      <span className="absolute left-2 flex h-3.5 w-3.5 items-center justify-center">
        <SelectPrimitive.ItemIndicator>
          <svg
            className="h-4 w-4 text-primary"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth="2.5"
            aria-hidden="true"
          >
            <path d="M5 12l5 5 9-9" strokeLinecap="round" strokeLinejoin="round" />
          </svg>
        </SelectPrimitive.ItemIndicator>
      </span>
      <SelectPrimitive.ItemText>{children}</SelectPrimitive.ItemText>
    </SelectPrimitive.Item>
  )
}

function itemsFromNodes(children: ReactNode): Array<{ value: string; label: ReactNode }> {
  const items: Array<{ value: string; label: ReactNode }> = []
  Children.forEach(children, (child) => {
    if (!isValidElement(child)) return
    const props = child.props as { value?: unknown; children?: ReactNode }
    if (child.type === SelectItem && typeof props.value === 'string') {
      items.push({ value: props.value, label: props.children })
    }
    if (props.children) items.push(...itemsFromNodes(props.children))
  })
  return items
}

function SelectSeparator({
  className,
  ...props
}: StringClassName<SelectPrimitive.Separator.Props>) {
  return (
    <SelectPrimitive.Separator className={cn('-mx-1 my-1 h-px bg-border', className)} {...props} />
  )
}

export {
  Select,
  SelectContent,
  SelectGroup,
  SelectItem,
  SelectLabel,
  SelectSeparator,
  SelectTrigger,
  SelectValue,
}

import { Menu as MenuPrimitive } from '@base-ui/react/menu'
import type { ComponentProps } from 'react'
import { cn, type StringClassName } from '../../utils/cn'
import { popupMotion } from '../../utils/overlay-motion'

const DropdownMenu = MenuPrimitive.Root
const DropdownMenuGroup = MenuPrimitive.Group
const DropdownMenuPortal = MenuPrimitive.Portal
const DropdownMenuSub = MenuPrimitive.SubmenuRoot
const DropdownMenuRadioGroup = MenuPrimitive.RadioGroup

function DropdownMenuTrigger({
  className,
  ...props
}: StringClassName<MenuPrimitive.Trigger.Props>) {
  return <MenuPrimitive.Trigger className={cn('cursor-pointer', className)} {...props} />
}

type PositionerProps = Pick<
  MenuPrimitive.Positioner.Props,
  'align' | 'alignOffset' | 'side' | 'sideOffset'
>

function DropdownMenuContent({
  className,
  sideOffset = 4,
  align,
  alignOffset,
  side,
  ...props
}: StringClassName<MenuPrimitive.Popup.Props> & PositionerProps) {
  return (
    <MenuPrimitive.Portal>
      <MenuPrimitive.Positioner
        align={align}
        alignOffset={alignOffset}
        side={side}
        sideOffset={sideOffset}
        className="isolate z-50 outline-none"
      >
        <MenuPrimitive.Popup
          className={cn(
            'z-50 min-w-40 max-w-(--available-width) overflow-hidden rounded-2xl border border-border bg-card p-1 text-foreground shadow-card outline-none',
            '[&>*]:rounded-sm [&>:first-child]:rounded-t-xl [&>:last-child]:rounded-b-xl',
            popupMotion,
            className,
          )}
          {...props}
        />
      </MenuPrimitive.Positioner>
    </MenuPrimitive.Portal>
  )
}

function DropdownMenuItem({
  className,
  inset,
  destructive,
  ...props
}: StringClassName<MenuPrimitive.Item.Props> & { inset?: boolean; destructive?: boolean }) {
  return (
    <MenuPrimitive.Item
      className={cn(
        'group relative flex cursor-pointer items-center gap-2 rounded-sm px-3 py-2 text-sm transition-colors outline-none select-none',
        'first:rounded-t-xl last:rounded-b-xl',
        'focus:bg-accent focus:text-accent-foreground',
        'data-highlighted:bg-accent data-highlighted:text-accent-foreground',
        'data-disabled:pointer-events-none data-disabled:opacity-50',
        inset && 'pl-8',
        destructive && 'text-destructive focus:bg-destructive/10 focus:text-destructive',
        className,
      )}
      {...props}
    />
  )
}

function DropdownMenuLabel({
  className,
  inset,
  ...props
}: StringClassName<MenuPrimitive.GroupLabel.Props> & { inset?: boolean }) {
  return (
    <MenuPrimitive.Group>
      <MenuPrimitive.GroupLabel
        className={cn(
          'px-3 py-1.5 text-xs font-semibold text-muted-foreground',
          inset && 'pl-8',
          className,
        )}
        {...props}
      />
    </MenuPrimitive.Group>
  )
}

function DropdownMenuSeparator({
  className,
  ...props
}: StringClassName<MenuPrimitive.Separator.Props>) {
  return (
    <MenuPrimitive.Separator className={cn('-mx-1 my-1 h-px bg-border', className)} {...props} />
  )
}

function DropdownMenuShortcut({ className, ...props }: ComponentProps<'span'>) {
  return (
    <span
      className={cn(
        'ml-auto text-xs tracking-widest text-muted-foreground',
        'group-focus:text-current group-data-[highlighted]:text-current',
        className,
      )}
      {...props}
    />
  )
}

export {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuPortal,
  DropdownMenuRadioGroup,
  DropdownMenuSeparator,
  DropdownMenuShortcut,
  DropdownMenuSub,
  DropdownMenuTrigger,
}

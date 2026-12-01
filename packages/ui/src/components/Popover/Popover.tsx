import { Popover as PopoverPrimitive } from '@base-ui/react/popover'
import { cn, type StringClassName } from '../../utils/cn'
import { popupMotion } from '../../utils/overlay-motion'

const Popover = PopoverPrimitive.Root

function PopoverTrigger({ className, ...props }: StringClassName<PopoverPrimitive.Trigger.Props>) {
  return <PopoverPrimitive.Trigger className={cn('cursor-pointer', className)} {...props} />
}

function PopoverContent({
  className,
  align = 'center',
  sideOffset = 4,
  side,
  alignOffset,
  ...props
}: StringClassName<PopoverPrimitive.Popup.Props> &
  Pick<PopoverPrimitive.Positioner.Props, 'align' | 'alignOffset' | 'side' | 'sideOffset'>) {
  return (
    <PopoverPrimitive.Portal>
      <PopoverPrimitive.Positioner
        align={align}
        alignOffset={alignOffset}
        side={side}
        sideOffset={sideOffset}
        className="isolate z-50"
      >
        <PopoverPrimitive.Popup
          // w-72 is the default panel width; the cap keeps it on screen, and callers override it (DatePicker: w-auto).
          className={cn(
            'z-50 w-72 max-w-(--available-width) rounded-2xl border border-border bg-card p-4 text-foreground shadow-card',
            popupMotion,
            className,
          )}
          {...props}
        />
      </PopoverPrimitive.Positioner>
    </PopoverPrimitive.Portal>
  )
}

export { Popover, PopoverContent, PopoverTrigger }

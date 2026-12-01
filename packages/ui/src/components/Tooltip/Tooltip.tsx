import { Tooltip as TooltipPrimitive } from '@base-ui/react/tooltip'
import { cn, type StringClassName } from '../../utils/cn'
import { popupMotion } from '../../utils/overlay-motion'

const TooltipProvider = TooltipPrimitive.Provider
const Tooltip = TooltipPrimitive.Root
const TooltipTrigger = TooltipPrimitive.Trigger

function TooltipContent({
  className,
  sideOffset = 4,
  side,
  align,
  alignOffset = 0,
  ...props
}: StringClassName<TooltipPrimitive.Popup.Props> &
  Pick<TooltipPrimitive.Positioner.Props, 'align' | 'alignOffset' | 'side' | 'sideOffset'>) {
  return (
    <TooltipPrimitive.Portal>
      <TooltipPrimitive.Positioner
        side={side}
        sideOffset={sideOffset}
        align={align}
        alignOffset={alignOffset}
        className="isolate z-50"
      >
        <TooltipPrimitive.Popup
          role="tooltip"
          className={cn(
            'z-50 max-w-xs overflow-hidden rounded-2xl bg-secondary px-3 py-1.5 text-xs text-secondary-foreground shadow-sm',
            popupMotion,
            className,
          )}
          {...props}
        />
      </TooltipPrimitive.Positioner>
    </TooltipPrimitive.Portal>
  )
}

export { Tooltip, TooltipContent, TooltipProvider, TooltipTrigger }

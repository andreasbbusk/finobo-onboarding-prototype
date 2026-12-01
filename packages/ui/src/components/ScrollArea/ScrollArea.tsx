import { ScrollArea as ScrollAreaPrimitive } from '@base-ui/react/scroll-area'
import { cn, type StringClassName } from '../../utils/cn'

function ScrollArea({
  className,
  children,
  'aria-label': ariaLabel,
  'aria-labelledby': ariaLabelledBy,
  ...props
}: StringClassName<ScrollAreaPrimitive.Root.Props>) {
  return (
    <ScrollAreaPrimitive.Root data-slot="scroll-area" className="relative" {...props}>
      <ScrollAreaPrimitive.Viewport
        data-slot="scroll-area-viewport"
        aria-label={ariaLabel}
        aria-labelledby={ariaLabelledBy}
        // Base UI renders the viewport as a focusable presentation div, which ARIA does not let carry a name.
        role={ariaLabel || ariaLabelledBy ? 'region' : 'presentation'}
        className={cn(
          // Caller's class is on the viewport. A max-h on the root does not cap an auto-height parent, because size-full becomes auto.
          // Contain overscroll only for a mouse on a list that overflows. A swipe on a short list, or past the end of a long one, still scrolls the page.
          'size-full transition-[color,box-shadow] pointer-fine:data-has-overflow-y:overscroll-contain focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
          className,
        )}
      >
        {children}
      </ScrollAreaPrimitive.Viewport>
      <ScrollBar />
    </ScrollAreaPrimitive.Root>
  )
}

// Vertical only. Base UI sets data-orientation, and this theme has no data-vertical or data-horizontal variant, so those utilities would leave the track with no width.
function ScrollBar() {
  return (
    <ScrollAreaPrimitive.Scrollbar
      data-slot="scroll-area-scrollbar"
      orientation="vertical"
      className="flex w-2.5 touch-none border-l border-l-transparent p-px select-none"
    >
      <ScrollAreaPrimitive.Thumb
        data-slot="scroll-area-thumb"
        // Rule is the cream hairline and reads beige on the white card.
        className="relative flex-1 rounded-full bg-chrome"
      />
    </ScrollAreaPrimitive.Scrollbar>
  )
}

export { ScrollArea }

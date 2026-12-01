import { Drawer as DrawerPrimitive } from '@base-ui/react/drawer'
import type { ComponentProps } from 'react'
import { cn, type StringClassName } from '../../utils/cn'
import { backdropMotion } from '../../utils/overlay-motion'

/** Drawer — slides in from the right and swipes back out to the right to close. */
function Drawer<Payload>({
  swipeDirection = 'right',
  ...props
}: DrawerPrimitive.Root.Props<Payload>) {
  return <DrawerPrimitive.Root swipeDirection={swipeDirection} {...props} />
}

const DrawerClose = DrawerPrimitive.Close
const createDrawerHandle = DrawerPrimitive.createHandle

function DrawerTrigger({ className, ...props }: StringClassName<DrawerPrimitive.Trigger.Props>) {
  return <DrawerPrimitive.Trigger className={cn('cursor-pointer', className)} {...props} />
}

function DrawerOverlay({ className, ...props }: StringClassName<DrawerPrimitive.Backdrop.Props>) {
  return (
    <DrawerPrimitive.Backdrop
      className={cn(
        'fixed inset-0 z-50 bg-foreground/30 backdrop-blur-sm',
        backdropMotion,
        // The backdrop fades with the swipe, and follows the finger without lag.
        'opacity-[calc(1-var(--drawer-swipe-progress))] data-swiping:duration-0',
        className,
      )}
      {...props}
    />
  )
}

function DrawerContent({
  className,
  children,
  showClose = true,
  ...props
}: StringClassName<DrawerPrimitive.Popup.Props> & {
  /** False when the content brings its own `DrawerClose`. */
  showClose?: boolean
}) {
  return (
    <DrawerPrimitive.Portal>
      <DrawerOverlay />
      <DrawerPrimitive.Viewport className="fixed inset-0 z-50 flex justify-end">
        <DrawerPrimitive.Popup
          className={cn(
            'relative h-full w-full max-w-md bg-card p-8 shadow-md',
            // `transform` rather than `translate`, so the swipe offset and the slide share one property.
            '[transform:translateX(var(--drawer-swipe-movement-x))] transition-transform duration-300 ease-in-out',
            'motion-safe:data-starting-style:[transform:translateX(100%)] motion-safe:data-ending-style:[transform:translateX(100%)]',
            // A flick closes faster than a slow drag. While swiping, the panel follows the finger.
            'motion-safe:data-ending-style:duration-[calc(var(--drawer-swipe-strength)*300ms)] data-swiping:duration-0 data-swiping:select-none',
            // Reduced motion fades the panel in and out where it stands.
            'motion-reduce:transition-opacity motion-reduce:duration-150 motion-reduce:data-starting-style:opacity-0 motion-reduce:data-ending-style:opacity-0',
            className,
          )}
          {...props}
        >
          {/* `contents` keeps the children laid out by the popup's own className. */}
          <DrawerPrimitive.Content className="contents">{children}</DrawerPrimitive.Content>
          {showClose && (
            <DrawerPrimitive.Close className="absolute right-4 top-4 cursor-pointer rounded-pill p-1 text-muted-foreground opacity-70 transition-opacity hover:opacity-100 focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2">
              <svg
                className="h-4 w-4"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth="2"
                aria-hidden="true"
              >
                <path d="M18 6L6 18M6 6l12 12" strokeLinecap="round" strokeLinejoin="round" />
              </svg>
              <span className="sr-only">Close</span>
            </DrawerPrimitive.Close>
          )}
        </DrawerPrimitive.Popup>
      </DrawerPrimitive.Viewport>
    </DrawerPrimitive.Portal>
  )
}

function DrawerHeader({ className, ...props }: ComponentProps<'div'>) {
  return <div className={cn('mb-6 flex flex-col gap-1.5', className)} {...props} />
}

function DrawerFooter({ className, ...props }: ComponentProps<'div'>) {
  return (
    <div
      className={cn('absolute right-0 bottom-0 left-0 flex flex-col gap-2 p-8', className)}
      {...props}
    />
  )
}

function DrawerTitle({ className, ...props }: StringClassName<DrawerPrimitive.Title.Props>) {
  return (
    <DrawerPrimitive.Title
      className={cn(
        'font-heading text-h4 text-balance wrap-break-word font-semibold text-foreground',
        className,
      )}
      {...props}
    />
  )
}

function DrawerDescription({
  className,
  ...props
}: StringClassName<DrawerPrimitive.Description.Props>) {
  return (
    <DrawerPrimitive.Description
      className={cn('text-sm text-muted-foreground', className)}
      {...props}
    />
  )
}

export {
  createDrawerHandle,
  Drawer,
  DrawerClose,
  DrawerContent,
  DrawerDescription,
  DrawerFooter,
  DrawerHeader,
  DrawerTitle,
  DrawerTrigger,
}

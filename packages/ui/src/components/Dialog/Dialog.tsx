import { Dialog as DialogPrimitive } from '@base-ui/react/dialog'
import type { ComponentProps } from 'react'
import { cn, type StringClassName } from '../../utils/cn'
import { backdropMotion, popupMotion } from '../../utils/overlay-motion'

const Dialog = DialogPrimitive.Root
const DialogPortal = DialogPrimitive.Portal
const DialogClose = DialogPrimitive.Close
/**
 * One dialog opened from many places, such as a row action in a list: each opener passes a payload
 * with `handle.openWithPayload(payload)`, and the dialog renders from it. The payload stays through
 * the closing animation, so no caller keeps "which item" in state of its own.
 */
const createDialogHandle = DialogPrimitive.createHandle

function DialogTrigger({ className, ...props }: StringClassName<DialogPrimitive.Trigger.Props>) {
  return <DialogPrimitive.Trigger className={cn('cursor-pointer', className)} {...props} />
}

function DialogOverlay({ className, ...props }: StringClassName<DialogPrimitive.Backdrop.Props>) {
  return (
    <DialogPrimitive.Backdrop
      className={cn(
        'fixed inset-0 z-50 bg-foreground/30 backdrop-blur-sm',
        backdropMotion,
        className,
      )}
      {...props}
    />
  )
}

function DialogContent({
  className,
  children,
  closeLabel = 'Close',
  ...props
}: StringClassName<DialogPrimitive.Popup.Props> & {
  /** Accessible name of the close button, in the page's language. */
  closeLabel?: string
}) {
  return (
    <DialogPortal>
      <DialogOverlay />
      <DialogPrimitive.Popup
        className={cn(
          // Centred with margins, because reduced motion strips every translate.
          'fixed inset-0 z-50 m-auto h-fit w-full max-w-lg',
          'rounded-2xl bg-card p-8 shadow-md',
          popupMotion,
          className,
        )}
        {...props}
      >
        {children}
        <DialogPrimitive.Close className="absolute right-4 top-4 cursor-pointer rounded-pill p-1 text-muted-foreground opacity-70 transition-opacity hover:opacity-100 focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2">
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
          <span className="sr-only">{closeLabel}</span>
        </DialogPrimitive.Close>
      </DialogPrimitive.Popup>
    </DialogPortal>
  )
}

function DialogHeader({ className, ...props }: ComponentProps<'div'>) {
  return <div className={cn('mb-6 flex flex-col gap-1.5', className)} {...props} />
}

function DialogFooter({ className, ...props }: ComponentProps<'div'>) {
  return (
    <div
      className={cn('mt-6 flex flex-col-reverse gap-2 sm:flex-row sm:justify-end', className)}
      {...props}
    />
  )
}

function DialogTitle({ className, ...props }: StringClassName<DialogPrimitive.Title.Props>) {
  return (
    <DialogPrimitive.Title
      className={cn(
        'font-heading text-h4 text-balance wrap-break-word font-semibold text-foreground',
        className,
      )}
      {...props}
    />
  )
}

function DialogDescription({
  className,
  ...props
}: StringClassName<DialogPrimitive.Description.Props>) {
  return (
    <DialogPrimitive.Description
      className={cn('text-sm text-muted-foreground', className)}
      {...props}
    />
  )
}

export {
  createDialogHandle,
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogOverlay,
  DialogPortal,
  DialogTitle,
  DialogTrigger,
}

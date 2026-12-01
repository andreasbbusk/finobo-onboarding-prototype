import type { Dialog as DialogPrimitive } from '@base-ui/react/dialog'
import type { Drawer as DrawerPrimitive } from '@base-ui/react/drawer'
import {
  type ComponentProps,
  type ComponentType,
  type ReactNode,
  useEffect,
  useSyncExternalStore,
} from 'react'
import {
  createDialogHandle,
  Dialog,
  DialogContent,
  DialogDescription,
  DialogTitle,
} from '../Dialog/Dialog'
import {
  createDrawerHandle,
  Drawer,
  DrawerContent,
  DrawerDescription,
  DrawerTitle,
} from '../Drawer/Drawer'

/** Tailwind's `max-sm`, in rem like the CSS: below it a centred dialog no longer fits with a margin. */
const PHONE_QUERY = '(width < 40rem)'

function subscribe(onChange: () => void) {
  const list = window.matchMedia(PHONE_QUERY)
  list.addEventListener('change', onChange)
  return () => list.removeEventListener('change', onChange)
}

function useIsPhone() {
  return useSyncExternalStore(
    subscribe,
    () => window.matchMedia(PHONE_QUERY).matches,
    () => false,
  )
}

type ResponsiveDialogHandle<Payload> = {
  dialog: DialogPrimitive.Handle<Payload>
  sheet: DrawerPrimitive.Handle<Payload>
  /** The payload it was last opened with, so it can reopen in the other container. */
  payload?: Payload
  /** A method, not a write in the hook: React's compiler rules forbid mutating a hook argument. */
  open: (payload: Payload, onPhone: boolean) => void
}

/** One content in two containers: a dialog from `sm` up, a bottom sheet on a phone. */
function createResponsiveDialogHandle<Payload = undefined>(): ResponsiveDialogHandle<Payload> {
  const handle: ResponsiveDialogHandle<Payload> = {
    dialog: createDialogHandle<Payload>(),
    sheet: createDrawerHandle<Payload>(),
    open(payload, onPhone) {
      handle.payload = payload
      ;(onPhone ? handle.sheet : handle.dialog).openWithPayload(payload)
    },
  }
  return handle
}

/** Opens the sheet on a phone and the dialog elsewhere. */
function useOpenResponsiveDialog<Payload>(handle: ResponsiveDialogHandle<Payload>) {
  const isPhone = useIsPhone()
  return (payload: Payload) => handle.open(payload, isPhone)
}

type ResponsiveDialogText = ComponentType<{ children: ReactNode }>

type ResponsiveDialogParts<Payload> = {
  payload: Payload | undefined
  /** The open container's own title and description, so the dialog or sheet is named by them. */
  Title: ResponsiveDialogText
  Description: ResponsiveDialogText
  close: () => void
}

// Slides up from the bottom and swipes down to close, full width; the curve is iOS's sheet curve.
// 90dvh leaves a strip of the page showing above the sheet, so it reads as on top of the page.
const SHEET =
  'flex h-auto max-h-[90dvh] w-full max-w-none flex-col self-end overflow-hidden rounded-t-2xl p-0 ease-[cubic-bezier(0.32,0.72,0,1)] [transform:translateY(var(--drawer-swipe-movement-y))] motion-safe:data-ending-style:[transform:translateY(100%)] motion-safe:data-starting-style:[transform:translateY(100%)]'

type ResponsiveDialogProps<Payload> = {
  handle: ResponsiveDialogHandle<Payload>
  /** The dialog's close button. The sheet closes by swipe, Escape or the content's own cancel. */
  closeLabel: string
  finalFocus?: ComponentProps<typeof DialogContent>['finalFocus']
  children: (parts: ResponsiveDialogParts<Payload>) => ReactNode
}

function ResponsiveDialog<Payload>(props: ResponsiveDialogProps<Payload>) {
  const { handle } = props
  const isPhone = useIsPhone()

  // An open one follows the layout across `sm`. The other container mounts its content afresh,
  // so whatever was typed starts over.
  useEffect(() => {
    const [from, to] = isPhone ? [handle.dialog, handle.sheet] : [handle.sheet, handle.dialog]
    if (!from.isOpen) return
    from.close()
    to.openWithPayload(handle.payload as Payload)
  }, [isPhone, handle])

  // Both, so a save that finishes after a move across `sm` closes the container now open.
  const close = () => {
    handle.dialog.close()
    handle.sheet.close()
  }

  return (
    <>
      <DesktopDialog {...props} close={close} />
      <PhoneSheet {...props} close={close} />
    </>
  )
}

type ContainerProps<Payload> = ResponsiveDialogProps<Payload> & { close: () => void }

function DesktopDialog<Payload>({
  handle,
  closeLabel,
  finalFocus,
  children,
  close,
}: ContainerProps<Payload>) {
  return (
    <Dialog handle={handle.dialog}>
      {({ payload }) => (
        // A long content scrolls inside the dialog, under the close button, instead of running off
        // the screen. The padding moves onto the scroller so focus rings at its edges stay visible.
        <DialogContent
          closeLabel={closeLabel}
          finalFocus={finalFocus}
          className="flex max-h-[calc(100dvh-2rem)] flex-col overflow-hidden p-0"
        >
          <div className="min-h-0 overflow-y-auto overscroll-contain p-8">
            {children({ payload, Title: DialogTitle, Description: DialogDescription, close })}
          </div>
        </DialogContent>
      )}
    </Dialog>
  )
}

function PhoneSheet<Payload>({ handle, finalFocus, children, close }: ContainerProps<Payload>) {
  return (
    <Drawer handle={handle.sheet} swipeDirection="down">
      {({ payload }) => (
        <DrawerContent showClose={false} className={SHEET} finalFocus={finalFocus}>
          {/* The grabber says the sheet swipes down to close. */}
          <div
            aria-hidden
            className="mx-auto mt-2 h-1 w-10 shrink-0 rounded-pill bg-muted-foreground/30"
          />
          {/* The bottom padding adds the home indicator's inset, so the last button clears it. */}
          <div className="min-h-0 overflow-y-auto overscroll-contain px-5 pt-4 pb-[calc(2rem+env(safe-area-inset-bottom,0px))]">
            {children({ payload, Title: DrawerTitle, Description: DrawerDescription, close })}
          </div>
        </DrawerContent>
      )}
    </Drawer>
  )
}

export { createResponsiveDialogHandle, ResponsiveDialog, useOpenResponsiveDialog }
export type { ResponsiveDialogText }

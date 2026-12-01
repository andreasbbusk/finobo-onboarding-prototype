import { Toast as ToastPrimitive } from '@base-ui/react/toast'
import { cva } from 'class-variance-authority'
import { createContext, use, useCallback, type ReactNode } from 'react'
import { cn, type StringClassName } from '../../utils/cn'
import { toastMotion } from '../../utils/toast-motion'

type ToastVariant = 'default' | 'success' | 'destructive'
type ToastContent = ReactNode | ((dismiss: () => void) => ReactNode)

type ToastData = {
  variant: ToastVariant
  className?: string
  content: ToastContent
}

const ProviderLabelContext = createContext<string | null>(null)

function ToastProvider({
  children,
  label,
  duration = 5000,
}: {
  children?: ReactNode
  /** Announced before each toast, the same role as the old provider label. */
  label?: string
  duration?: number
}) {
  return (
    <ToastPrimitive.Provider timeout={duration}>
      <ProviderLabelContext value={label ?? null}>{children}</ProviderLabelContext>
    </ToastPrimitive.Provider>
  )
}

const viewportClass = [
  'fixed z-[100]',
  // Phone: the full bottom edge, above the home indicator.
  'inset-x-4 bottom-[max(1rem,env(safe-area-inset-bottom))]',
  // Wider screens: the bottom-right corner.
  'md:inset-x-auto md:right-4 md:bottom-4 md:w-sm',
].join(' ')

function ToastViewport({
  className,
  label,
  ...props
}: StringClassName<ToastPrimitive.Viewport.Props> & {
  /**
   * Region label. `{hotkey}` is replaced with F6, the key Base UI uses to move focus here.
   */
  label?: string
}) {
  const { toasts, close } = ToastPrimitive.useToastManager<ToastData>()
  const providerLabel = use(ProviderLabelContext)

  return (
    <ToastPrimitive.Viewport
      aria-label={label?.replaceAll('{hotkey}', 'F6')}
      className={cn(viewportClass, className)}
      {...props}
    >
      {toasts.map((item) => {
        const data = item.data
        if (!data) return null
        return (
          <ToastPrimitive.Root
            key={item.id}
            toast={item}
            className={cn(toastVariants({ variant: data.variant }), data.className)}
          >
            <ToastPrimitive.Content className={contentClass}>
              {providerLabel ? <span className="sr-only">{providerLabel}</span> : null}
              {typeof data.content === 'function'
                ? data.content(() => close(item.id))
                : data.content}
            </ToastPrimitive.Content>
          </ToastPrimitive.Root>
        )
      })}
    </ToastPrimitive.Viewport>
  )
}

const toastVariants = cva(
  ['group pointer-events-auto overflow-hidden rounded-2xl shadow-card select-none', toastMotion],
  {
    variants: {
      variant: {
        default: 'bg-card text-foreground border border-border',
        success: 'bg-sage-wash text-foreground border border-success',
        destructive: 'destructive bg-destructive text-destructive-foreground border-none',
      },
    },
    defaultVariants: {
      variant: 'default',
    },
  },
)

const contentClass = [
  'flex h-full items-start gap-3 p-4',
  'transition-opacity duration-250 data-behind:opacity-0 data-expanded:opacity-100',
].join(' ')

/**
 * Shows a toast. Call the returned function from an event or a mutation callback;
 * Pass a render function as `content` when an action needs to dismiss its toast.
 */
function useToast() {
  const { add } = ToastPrimitive.useToastManager<ToastData>()
  return useCallback(
    ({
      variant = 'default',
      className,
      timeout,
      content,
    }: {
      variant?: ToastVariant
      className?: string
      /** Overrides the provider's `duration` for this toast. */
      timeout?: number
      content: ToastContent
    }) => add({ timeout, data: { variant, className, content } }),
    [add],
  )
}

function ToastAction({
  className,
  altText,
  ...props
}: StringClassName<ToastPrimitive.Action.Props> & { altText?: string }) {
  void altText
  return (
    <ToastPrimitive.Action
      className={cn(
        'inline-flex shrink-0 cursor-pointer items-center justify-center rounded-pill border border-border bg-transparent px-3 py-1',
        'text-xs font-semibold transition-colors hover:bg-accent hover:text-accent-foreground',
        'focus:outline-none focus:ring-2 focus:ring-ring',
        'disabled:pointer-events-none disabled:opacity-50',
        'group-[.destructive]:border-destructive-foreground/30 group-[.destructive]:text-destructive-foreground',
        'group-[.destructive]:hover:bg-accent group-[.destructive]:hover:text-accent-foreground',
        className,
      )}
      {...props}
    />
  )
}

function ToastClose({ className, ...props }: StringClassName<ToastPrimitive.Close.Props>) {
  return (
    <ToastPrimitive.Close
      className={cn(
        'ml-auto shrink-0 cursor-pointer rounded-pill p-0.5 text-muted-foreground transition-colors',
        // A centred 44px hit area around the 20px button, as on Checkbox.
        'relative after:absolute after:top-1/2 after:left-1/2 after:size-touch after:-translate-1/2',
        'hover:text-foreground focus:outline-none focus:ring-2 focus:ring-ring',
        'group-[.destructive]:text-destructive-foreground group-[.destructive]:hover:text-destructive-foreground',
        className,
      )}
      aria-label="Close"
      {...props}
    >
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
    </ToastPrimitive.Close>
  )
}

function ToastTitle({ className, ...props }: StringClassName<ToastPrimitive.Title.Props>) {
  return <ToastPrimitive.Title className={cn('text-sm font-semibold', className)} {...props} />
}

function ToastDescription({
  className,
  ...props
}: StringClassName<ToastPrimitive.Description.Props>) {
  return (
    <ToastPrimitive.Description
      className={cn(
        'text-xs text-muted-foreground group-[.destructive]:text-destructive-foreground',
        className,
      )}
      {...props}
    />
  )
}

export {
  ToastAction,
  ToastClose,
  ToastDescription,
  ToastProvider,
  ToastTitle,
  ToastViewport,
  useToast,
}

import { cn } from '@finobo/ui'
import { createLink, useRouter } from '@tanstack/react-router'
import { AlignLeft } from 'lucide-react'
import {
  type ComponentProps,
  createContext,
  type ReactNode,
  use,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react'
import { useIsMobile } from '~/hooks/use-is-mobile'
import * as m from '~/paraglide/messages.js'

const SIDEBAR_MOBILE_ID = 'sidebar-mobile'

// CSS, not JS, so the slide stays smooth while the next route renders.
const SLIDE = 'transition-[translate,scale,border-radius] ease-panel motion-reduce:transition-none'

// Scale, not height, so no frame reflows the page.
const PAGE_ASIDE = 'translate-x-[calc(100%-var(--sidebar-peek))] scale-99 rounded-lg'

function slideDuration(open: boolean) {
  return open ? 'duration-250' : 'duration-200'
}

type SidebarContextValue = {
  isMobile: boolean
  openMobile: boolean
  setOpenMobile: (open: boolean) => void
  toggleSidebar: () => void
}

const SidebarContext = createContext<SidebarContextValue | null>(null)

export function useSidebar() {
  const sidebar = use(SidebarContext)
  if (!sidebar) throw new Error('useSidebar must be used within a SidebarProvider.')
  return sidebar
}

export function SidebarProvider({ children }: { children: ReactNode }) {
  const isMobile = useIsMobile()
  const [openMobile, setOpenMobile] = useState(false)
  const router = useRouter()

  // The menu is phone-only. Crossing to desktop closes it, so it does not come back open, and
  // take focus, when the window narrows again.
  if (!isMobile && openMobile) setOpenMobile(false)

  // Any navigation closes the menu, including a tap on the page already shown.
  useEffect(() => router.subscribe('onBeforeNavigate', () => setOpenMobile(false)), [router])

  const sidebar = useMemo(
    () => ({
      isMobile,
      openMobile,
      setOpenMobile,
      toggleSidebar: () => setOpenMobile((open) => !open),
    }),
    [isMobile, openMobile],
  )

  return (
    <SidebarContext value={sidebar}>
      {/* Fixed shell dimensions: the rail width and how much page peeks past the open mobile sidebar. */}
      <div
        data-slot="sidebar-wrapper"
        className="relative flex h-svh w-full bg-sidebar [--sidebar-peek:8rem] [--sidebar-width:13.5rem] max-md:overflow-hidden"
      >
        {children}
      </div>
    </SidebarContext>
  )
}

export function Sidebar({ children }: { children: ReactNode }) {
  const { isMobile } = useSidebar()
  const nav = (
    <nav className="flex h-full min-h-0 flex-col gap-3 overflow-y-auto px-3 py-4 md:gap-6 md:py-6">
      {children}
    </nav>
  )

  return isMobile ? (
    <SidebarMobile>{nav}</SidebarMobile>
  ) : (
    <aside data-slot="sidebar" className="hidden h-full w-(--sidebar-width) shrink-0 md:block">
      {nav}
    </aside>
  )
}

// Passive, so the cleanup refocuses the trigger once the page is no longer `inert`.
function useFocusWhileOpen(open: boolean) {
  const panelRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!open) return
    const trigger = document.activeElement
    panelRef.current?.focus()
    return () => {
      if (trigger instanceof HTMLElement) trigger.focus()
    }
  }, [open])

  return panelRef
}

function SidebarMobile({ children }: { children: ReactNode }) {
  const { openMobile: open, setOpenMobile } = useSidebar()
  const panelRef = useFocusWhileOpen(open)

  return (
    <div className="pointer-events-none absolute inset-0 z-20 overflow-hidden">
      <div
        ref={panelRef}
        id={SIDEBAR_MOBILE_ID}
        role="dialog"
        aria-modal={open || undefined}
        aria-hidden={open ? undefined : true}
        aria-label={m.nav_sidebar()}
        inert={!open}
        tabIndex={-1}
        data-slot="sidebar-mobile"
        onKeyDown={(event) => {
          if (event.key !== 'Escape') return
          event.preventDefault()
          setOpenMobile(false)
        }}
        className={cn(
          'pointer-events-auto flex h-full w-[calc(100%-var(--sidebar-peek))] flex-col bg-sidebar text-sidebar-foreground outline-none',
          SLIDE,
          slideDuration(open),
          !open && '-translate-x-full',
        )}
      >
        {children}
      </div>
    </div>
  )
}

export function SidebarTrigger() {
  const { isMobile, openMobile, toggleSidebar } = useSidebar()

  return (
    <button
      type="button"
      data-slot="sidebar-trigger"
      aria-label={m.nav_toggle_sidebar()}
      aria-expanded={isMobile ? openMobile : undefined}
      aria-controls={isMobile ? SIDEBAR_MOBILE_ID : undefined}
      className="group relative inline-flex size-6 cursor-pointer items-center justify-start text-ink transition-transform after:absolute after:-inset-2.5 focus-visible:outline-none active:scale-[0.96] md:hidden"
      onClick={toggleSidebar}
    >
      <AlignLeft
        aria-hidden
        className="size-5 stroke-[1.75] transition-[stroke-width] duration-150 group-hover:stroke-2 group-focus-visible:stroke-2"
      />
    </button>
  )
}

export function SidebarMenu({ className, ...props }: ComponentProps<'ul'>) {
  return (
    <ul data-slot="sidebar-menu" className={cn('flex flex-col gap-0.5', className)} {...props} />
  )
}

export function SidebarMenuItem(props: ComponentProps<'li'>) {
  return <li data-slot="sidebar-menu-item" {...props} />
}

export const SidebarMenuLink = createLink(function SidebarMenuAnchor({
  className,
  ...props
}: ComponentProps<'a'>) {
  return (
    <a
      data-slot="sidebar-menu-link"
      className={cn(
        'flex h-11 w-full items-center gap-3 rounded-xl px-3 text-body font-medium text-control transition-colors duration-150 hover:text-primary focus-visible:ring-2 focus-visible:ring-sidebar-ring focus-visible:outline-none data-[status=active]:font-semibold data-[status=active]:text-primary md:text-small [&>svg]:size-5 [&>svg]:shrink-0 [&>svg]:stroke-[1.75] md:[&>svg]:size-4.5',
        className,
      )}
      {...props}
    />
  )
})

// The bar renders twice: below `md` it sits above the panel, from `md` it sticks inside it.
export function SidebarInset({ header, children }: { header: ReactNode; children: ReactNode }) {
  return (
    <PageSlide>
      <div data-slot="sidebar-inset" className="flex h-full min-h-0 min-w-0 flex-1 flex-col">
        <header className="flex h-16 shrink-0 items-center justify-between px-3 md:hidden">
          {header}
        </header>
        <main className="flex min-h-0 min-w-0 flex-1 flex-col overflow-auto bg-card text-card-foreground max-md:rounded-t-2xl max-md:overscroll-y-none md:my-2 md:mr-2 md:rounded-2xl md:shadow-card">
          {/* `h-15` centres the bar on the rail's logo. */}
          <header className="sticky top-0 z-10 hidden h-15 shrink-0 items-center justify-between border-b border-border/40 bg-card px-4 md:flex">
            {header}
          </header>
          {/* `clip`, not `hidden`, so sticky elements in the page still stick to the panel. */}
          <div className="flex flex-1 flex-col overflow-x-clip">{children}</div>
        </main>
      </div>
    </PageSlide>
  )
}

function PageSlide({ children }: { children: ReactNode }) {
  const { isMobile, openMobile, setOpenMobile } = useSidebar()
  const open = isMobile && openMobile

  return (
    <div
      data-slot="sidebar-viewport"
      className={cn(
        'flex h-full min-w-0 flex-1 max-md:relative max-md:z-30 max-md:overflow-hidden max-md:bg-background',
        SLIDE,
        slideDuration(open),
        open && PAGE_ASIDE,
      )}
    >
      <div className="flex h-full min-h-0 w-full min-w-0 flex-1" inert={open}>
        {children}
      </div>
      <button
        type="button"
        aria-label={m.nav_close_sidebar()}
        aria-hidden={open ? undefined : true}
        tabIndex={-1}
        className={cn(
          'absolute inset-0 z-20 cursor-pointer bg-foreground/40 transition-opacity ease-panel md:hidden',
          slideDuration(open),
          open ? 'pointer-events-auto opacity-100' : 'pointer-events-none opacity-0',
        )}
        onClick={() => setOpenMobile(false)}
      />
    </div>
  )
}

import { Tabs as TabsPrimitive } from '@base-ui/react/tabs'
import { LayoutGroup, motion } from 'motion/react'
import { createContext, use, useId, useState } from 'react'
import { cn, type StringClassName } from '../../utils/cn'

type TabsVariant = 'pill' | 'underline'

const TabsVariantContext = createContext<TabsVariant>('pill')

/** The underline needs the selected value; Base UI does not put it on the tab list. */
const TabsValueContext = createContext<TabsPrimitive.Tab.Value | undefined>(undefined)

function Tabs({
  value,
  defaultValue,
  onValueChange,
  ...props
}: StringClassName<TabsPrimitive.Root.Props>) {
  const [uncontrolled, setUncontrolled] = useState(defaultValue)
  const current = value ?? uncontrolled

  return (
    <TabsValueContext value={current}>
      <TabsPrimitive.Root
        value={current}
        onValueChange={(next, eventDetails) => {
          setUncontrolled(next)
          onValueChange?.(next, eventDetails)
        }}
        {...props}
      />
    </TabsValueContext>
  )
}

const listVariants: Record<TabsVariant, string> = {
  pill: 'inline-flex h-10 items-center gap-1 overflow-hidden rounded-2xl bg-muted p-1 text-muted-foreground',
  // Scrolls sideways when the tabs outgrow the row; the scrollbar is hidden.
  underline: 'flex gap-5 overflow-x-auto overscroll-x-contain [scrollbar-width:none]',
}

const triggerVariants: Record<TabsVariant, string> = {
  pill: cn(
    'inline-flex cursor-pointer items-center justify-center whitespace-nowrap rounded-xl px-4 py-1.5 text-sm font-semibold',
    'transition-all',
    'focus-visible:ring-offset-2',
    'data-active:bg-secondary data-active:text-secondary-foreground',
  ),
  underline: cn(
    'relative flex h-11 shrink-0 cursor-pointer items-center whitespace-nowrap text-h5 font-semibold text-muted-foreground',
    'transition-colors duration-150 ease-out data-active:text-foreground',
  ),
}

function TabsList({
  className,
  variant = 'pill',
  ...props
}: StringClassName<TabsPrimitive.List.Props> & { variant?: TabsVariant }) {
  // Scoped, so two tab lists on one page do not share an underline.
  const layoutId = useId()
  return (
    <TabsVariantContext value={variant}>
      <LayoutGroup id={layoutId}>
        <TabsPrimitive.List className={cn(listVariants[variant], className)} {...props} />
      </LayoutGroup>
    </TabsVariantContext>
  )
}

function TabsTrigger({ className, children, ...props }: StringClassName<TabsPrimitive.Tab.Props>) {
  const variant = use(TabsVariantContext)
  const isActive = use(TabsValueContext) === props.value

  return (
    <TabsPrimitive.Tab
      className={cn(
        triggerVariants[variant],
        'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring',
        'disabled:pointer-events-none disabled:opacity-50',
        'aria-disabled:pointer-events-none aria-disabled:opacity-50',
        className,
      )}
      {...props}
    >
      {children}
      {/* One shared underline: `layoutId` carries it from the old tab to the new one. */}
      {variant === 'underline' && isActive ? (
        <motion.span
          layoutId="tabs-underline"
          aria-hidden
          transition={{ duration: 0.28, ease: [0.2, 0, 0, 1] }}
          className="absolute inset-x-0 bottom-1 h-0.5 rounded-full bg-foreground"
        />
      ) : null}
    </TabsPrimitive.Tab>
  )
}

function TabsContent({ className, ...props }: StringClassName<TabsPrimitive.Panel.Props>) {
  return (
    <TabsPrimitive.Panel
      className={cn(
        'mt-4',
        'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
        className,
      )}
      {...props}
    />
  )
}

export { Tabs, TabsContent, TabsList, TabsTrigger }

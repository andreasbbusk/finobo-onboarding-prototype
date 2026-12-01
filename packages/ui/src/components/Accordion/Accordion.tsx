import { Accordion as AccordionPrimitive } from '@base-ui/react/accordion'
import { cn, type StringClassName } from '../../utils/cn'

const Accordion = AccordionPrimitive.Root

function AccordionItem({ className, ...props }: StringClassName<AccordionPrimitive.Item.Props>) {
  return <AccordionPrimitive.Item className={cn('border-b border-border', className)} {...props} />
}

function AccordionTrigger({
  className,
  children,
  ...props
}: StringClassName<AccordionPrimitive.Trigger.Props>) {
  return (
    <AccordionPrimitive.Header className="flex">
      <AccordionPrimitive.Trigger
        className={cn(
          'flex flex-1 cursor-pointer items-center justify-between py-4 text-sm font-semibold text-foreground',
          'transition-all hover:underline',
          'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
          'aria-disabled:pointer-events-none aria-disabled:opacity-50',
          'data-panel-open:[&>svg]:rotate-180',
          className,
        )}
        {...props}
      >
        {children}
        <svg
          className="h-4 w-4 shrink-0 text-muted-foreground transition-transform duration-200"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          strokeWidth="2"
          aria-hidden="true"
        >
          <path d="M6 9l6 6 6-6" strokeLinecap="round" strokeLinejoin="round" />
        </svg>
      </AccordionPrimitive.Trigger>
    </AccordionPrimitive.Header>
  )
}

function AccordionContent({
  className,
  children,
  ...props
}: StringClassName<AccordionPrimitive.Panel.Props>) {
  return (
    <AccordionPrimitive.Panel
      className={cn(
        'h-(--accordion-panel-height) overflow-hidden text-sm transition-[height] duration-200',
        'data-starting-style:h-0 data-ending-style:h-0 motion-reduce:duration-0',
      )}
      {...props}
    >
      <div className={cn('pt-0 pb-4', className)}>{children}</div>
    </AccordionPrimitive.Panel>
  )
}

export { Accordion, AccordionContent, AccordionItem, AccordionTrigger }

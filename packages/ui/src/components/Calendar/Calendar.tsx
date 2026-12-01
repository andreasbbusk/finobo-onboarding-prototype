import { ChevronLeft } from 'lucide-react'
import * as React from 'react'
import { DayPicker, type ChevronProps, type DayButtonProps } from 'react-day-picker'
import { da, enUS } from 'react-day-picker/locale'
import { cn } from '../../utils/cn'
import { calendarClassNames, type CalendarSize } from './calendar-class-names'

const DEFAULT_START_MONTH = new Date(1900, 0, 1)
const DEFAULT_END_MONTH = new Date(new Date().getFullYear() + 10, 11, 1)

const CHEVRON_ROTATION = {
  left: undefined,
  right: 'rotate-180',
  up: 'rotate-90',
  down: '-rotate-90',
} as const

// The day button is a slot react-day-picker renders, so the size reaches it through context.
const CalendarSizeContext = React.createContext<CalendarSize>('md')

const SELECTED_DAY =
  'bg-secondary text-secondary-foreground hover:bg-secondary-hover active:bg-secondary-active'

function CalendarChevron({ orientation = 'left', size = 16, className }: ChevronProps) {
  return (
    <ChevronLeft
      aria-hidden
      className={cn(CHEVRON_ROTATION[orientation], className)}
      size={size}
      strokeWidth={1.75}
    />
  )
}

function CalendarDayButton({ day: _day, modifiers, className, ...props }: DayButtonProps) {
  const ref = React.useRef<HTMLButtonElement>(null)
  const lg = React.useContext(CalendarSizeContext) === 'lg'
  // A single day or a range edge. The ring sits inside: outside it is ink-on-ink or white-on-white.
  const hasInkFill = modifiers.selected && !modifiers.range_middle

  React.useEffect(() => {
    if (modifiers.focused) ref.current?.focus()
  }, [modifiers.focused])

  return (
    <button
      ref={ref}
      type="button"
      className={cn(
        'flex cursor-pointer items-center justify-center hover:bg-secondary/8',
        lg
          ? 'aspect-square w-full max-w-12 rounded-full text-body text-ink-muted tabular-nums'
          : 'h-8 w-8 rounded-lg text-sm',
        'focus-visible:relative focus-visible:z-10 focus-visible:outline-none focus-visible:ring-2',
        hasInkFill
          ? 'focus-visible:ring-inset focus-visible:ring-secondary-foreground'
          : 'focus-visible:ring-offset-2 focus-visible:ring-ring',
        modifiers.today &&
          (lg ? 'font-semibold underline decoration-2 underline-offset-4' : 'bg-muted'),
        // Coral wash, not sage: sage means done, and an open day is still to come.
        modifiers.available && 'bg-coral-wash text-foreground font-bold',
        modifiers.outside && 'text-muted-foreground',
        // At lg every day without a slot is disabled, so fading them would grey out most of the month.
        modifiers.disabled && (lg ? 'pointer-events-none' : 'pointer-events-none opacity-50'),
        modifiers.range_middle && 'rounded-none bg-muted text-foreground hover:bg-muted',
        // Last, so the ink fill replaces the today and available backgrounds.
        hasInkFill && cn(SELECTED_DAY, lg && 'font-bold'),
        className,
      )}
      {...props}
    />
  )
}

export type CalendarProps = React.ComponentProps<typeof DayPicker> & {
  size?: CalendarSize
}

/**
 * Month grid with native month and year selects. Weekdays start on Monday.
 * Month names and screen reader labels follow `locale`, Danish by default.
 */
function Calendar({
  className,
  classNames,
  showOutsideDays = true,
  captionLayout = 'dropdown',
  startMonth = DEFAULT_START_MONTH,
  endMonth = DEFAULT_END_MONTH,
  components,
  locale = da,
  size = 'md',
  ...props
}: CalendarProps) {
  return (
    <CalendarSizeContext.Provider value={size}>
      <DayPicker
        showOutsideDays={showOutsideDays}
        captionLayout={captionLayout}
        startMonth={startMonth}
        endMonth={endMonth}
        className={cn(className)}
        classNames={calendarClassNames(captionLayout, props.showWeekNumber, size, classNames)}
        components={{
          Chevron: CalendarChevron,
          DayButton: CalendarDayButton,
          ...components,
        }}
        {...props}
        locale={locale}
        weekStartsOn={1}
      />
    </CalendarSizeContext.Provider>
  )
}

/** Month names and screen-reader labels for each app language, to pass as `locale`. */
const CALENDAR_LOCALES = { da, en: enUS } as const

export { Calendar, CALENDAR_LOCALES }

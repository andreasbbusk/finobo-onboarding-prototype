import type { ClassNames } from 'react-day-picker'
import { getDefaultClassNames } from 'react-day-picker'
import { cn } from '../../utils/cn'

const quietButton = [
  'inline-flex size-8 cursor-pointer items-center justify-center rounded-lg text-foreground',
  'hover:bg-secondary/8',
  'focus-visible:relative focus-visible:z-10 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
  'aria-disabled:opacity-50 disabled:pointer-events-none disabled:opacity-50',
]

export type CalendarSize = 'md' | 'lg'

const roundNavButton =
  'size-10 rounded-full border-2 border-input aria-disabled:opacity-35 disabled:opacity-35'

/**
 * Tailwind classes for the calendar grid. Selected days use ink, not coral:
 * a day number is not an action. `lg` is the inline booking calendar.
 */
export function calendarClassNames(
  captionLayout: string,
  showWeekNumber: boolean | undefined,
  size: CalendarSize,
  classNames: Partial<ClassNames> | undefined,
): Partial<ClassNames> {
  const lg = size === 'lg'
  const defaults = getDefaultClassNames()

  return {
    // min-w-72 keeps the seven day columns tappable; the lg calendar fills its container instead.
    root: cn('w-fit min-w-72 p-3', lg && 'mx-auto w-full min-w-0 max-w-sm p-0', defaults.root),
    months: cn('relative flex flex-col gap-4', defaults.months),
    month: cn('flex w-full flex-col gap-4', defaults.month),
    nav: cn('absolute inset-x-0 top-0 flex items-center justify-between', defaults.nav),
    button_previous: cn(quietButton, lg && roundNavButton, defaults.button_previous),
    button_next: cn(quietButton, lg && roundNavButton, defaults.button_next),
    month_caption: cn(
      'flex h-8 w-full items-center justify-center px-12',
      lg && 'h-10',
      defaults.month_caption,
    ),
    dropdowns: cn(
      'flex h-8 items-center justify-center gap-1.5 text-sm font-medium',
      defaults.dropdowns,
    ),
    dropdown_root: cn(
      'relative rounded-lg',
      'focus-within:z-10 focus-within:ring-2 focus-within:ring-ring focus-within:ring-offset-2',
      defaults.dropdown_root,
    ),
    // The month and year controls are native selects. 16px keeps iOS from zooming.
    dropdown: cn('absolute inset-0 z-10 cursor-pointer text-body opacity-0', defaults.dropdown),
    caption_label: cn(
      'font-medium select-none',
      captionLayout === 'label' ? 'text-sm' : 'flex items-center gap-1 rounded-lg text-sm',
      lg && 'text-body font-semibold first-letter:uppercase',
      defaults.caption_label,
    ),
    month_grid: cn('w-full border-collapse overflow-visible', defaults.month_grid),
    weekdays: cn('flex', lg && 'gap-1', defaults.weekdays),
    weekday: cn(
      'flex-1 text-center text-xs font-normal text-muted-foreground select-none',
      lg && 'text-small text-ink-muted font-semibold first-letter:uppercase',
      defaults.weekday,
    ),
    week: cn('mt-2 flex w-full overflow-visible', lg && 'mt-1 gap-1 sm:mt-2', defaults.week),
    week_number_header: cn('w-8 select-none', defaults.week_number_header),
    week_number: cn('text-xs text-muted-foreground select-none', defaults.week_number),
    day: cn(
      'relative flex h-8 flex-1 items-center justify-center overflow-visible p-0 text-center select-none',
      // Squares a range's ends at the week's edges. lg days are round, so they keep their shape.
      lg
        ? 'h-auto'
        : [
            showWeekNumber
              ? '[&:nth-child(2)[data-selected=true]_button]:rounded-s-lg'
              : '[&:first-child[data-selected=true]_button]:rounded-s-lg',
            '[&:last-child[data-selected=true]_button]:rounded-e-lg',
          ],
      defaults.day,
    ),
    range_start: cn('rounded-s-lg bg-muted', defaults.range_start),
    range_middle: cn('rounded-none bg-muted', defaults.range_middle),
    range_end: cn('rounded-e-lg bg-muted', defaults.range_end),
    today: cn(defaults.today),
    outside: cn('text-muted-foreground', defaults.outside),
    disabled: cn(!lg && 'text-muted-foreground opacity-50', defaults.disabled),
    hidden: cn('invisible', defaults.hidden),
    ...classNames,
  }
}

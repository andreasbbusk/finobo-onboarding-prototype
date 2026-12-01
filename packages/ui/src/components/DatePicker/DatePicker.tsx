import * as React from 'react'
import type { Matcher } from 'react-day-picker'
import { Calendar, type CalendarProps } from '../Calendar/Calendar'
import { Icon } from '../Icon/Icon'
import { Input } from '../Input/Input'
import { Popover, PopoverContent, PopoverTrigger } from '../Popover/Popover'
import { keepCaret } from './caret'
import {
  DATE_MAX_LENGTH,
  DATE_PLACEHOLDER,
  formatDate,
  parseDate,
  typedDateText,
} from './numeric-date'

export interface DatePickerProps {
  id?: string
  name?: string
  required?: boolean
  /**
   * Selected calendar day, shown as `dd/mm/yyyy`. `null` means the field holds
   * text that is not a date. Setting `undefined` empties the field.
   */
  value: Date | null | undefined
  /** Called with `undefined` for an empty field and `null` for text that is not a date. */
  onChange?: (date: Date | null | undefined) => void
  onBlur?: React.FocusEventHandler<HTMLInputElement>
  onFocus?: React.FocusEventHandler<HTMLInputElement>
  placeholder?: string
  disabled?: boolean
  hasError?: boolean
  'aria-label'?: string
  'aria-describedby'?: string
  captionLayout?: CalendarProps['captionLayout']
  startMonth?: Date
  endMonth?: Date
  /**
   * Days the calendar cannot select. Typed dates are not checked, so validate
   * the range in the form. Separate from `disabled`, which disables the field.
   */
  disabledDays?: Matcher | Matcher[]
  /** Calendar month names and screen reader labels. Danish by default. */
  locale?: CalendarProps['locale']
  /** Accessible name of the calendar button. */
  openCalendarLabel?: string
}

function toValue(text: string) {
  return text.trim() === '' ? undefined : (parseDate(text) ?? null)
}

function isSameValue(a: Date | null | undefined, b: Date | null | undefined) {
  return a && b ? a.getTime() === b.getTime() : a === b
}

/**
 * Numeric date field. Type `dd/mm/yyyy`, or open the calendar from the icon.
 * Slashes are added as you type, and `.`, `/` and `-` all work as separators.
 * Leaving the field writes a valid date in full.
 */
function DatePicker({
  id,
  name,
  required,
  value,
  onChange,
  onBlur,
  onFocus,
  placeholder = DATE_PLACEHOLDER,
  disabled,
  hasError,
  'aria-label': ariaLabel,
  'aria-describedby': ariaDescribedBy,
  captionLayout = 'dropdown',
  startMonth,
  endMonth,
  disabledDays,
  locale,
  openCalendarLabel = 'Vælg dato',
}: DatePickerProps) {
  const formatted = value ? formatDate(value) : ''
  const [open, setOpen] = React.useState(false)
  const [draft, setDraft] = React.useState<string | null>(null)
  const [month, setMonth] = React.useState<Date | undefined>(value ?? undefined)
  // Typed text stays only while it means the same as `value`, so a reset or a
  // new date from the parent replaces it.
  const text = draft !== null && isSameValue(toValue(draft), value) ? draft : formatted

  function handleOpenChange(next: boolean) {
    setOpen(next)
    if (next && value) setMonth(value)
  }

  function commitText(next: string) {
    const cleaned = typedDateText(next, text)
    setDraft(cleaned)
    const nextValue = toValue(cleaned)
    if (nextValue) setMonth(nextValue)
    if (!isSameValue(nextValue, value)) onChange?.(nextValue)
  }

  function handleBlur(event: React.FocusEvent<HTMLInputElement>) {
    if (value) setDraft(null)
    onBlur?.(event)
  }

  function handleSelect(date: Date | undefined) {
    onChange?.(date)
    setDraft(null)
    setOpen(false)
    if (date) setMonth(date)
  }

  return (
    <div className="relative">
      <Input
        id={id}
        name={name}
        required={required}
        value={text}
        placeholder={placeholder}
        inputMode="numeric"
        maxLength={DATE_MAX_LENGTH}
        disabled={disabled}
        hasError={hasError}
        aria-label={ariaLabel}
        aria-describedby={ariaDescribedBy}
        className="pr-9"
        onChange={(event) => {
          commitText(event.target.value)
          keepCaret(event.target)
        }}
        onBlur={handleBlur}
        onFocus={onFocus}
        onKeyDown={(event) => {
          if (event.key === 'ArrowDown') {
            event.preventDefault()
            handleOpenChange(true)
          }
        }}
      />
      <Popover open={open} onOpenChange={handleOpenChange}>
        <PopoverTrigger
          render={
            <button
              type="button"
              disabled={disabled}
              aria-label={openCalendarLabel}
              className="absolute top-1/2 right-2 inline-flex size-6 -translate-y-1/2 cursor-pointer items-center justify-center rounded-md text-muted-foreground hover:text-foreground focus-visible:ring-ring focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-offset-2 disabled:pointer-events-none disabled:opacity-50"
            />
          }
        >
          <Icon size={16}>
            <rect x="3" y="4" width="18" height="18" rx="2" />
            <path d="M16 2v4M8 2v4M3 10h18" />
          </Icon>
        </PopoverTrigger>
        <PopoverContent align="end" className="w-auto p-0">
          <Calendar
            mode="single"
            selected={value ?? undefined}
            month={month}
            onMonthChange={setMonth}
            captionLayout={captionLayout}
            startMonth={startMonth}
            endMonth={endMonth}
            disabled={disabledDays}
            locale={locale}
            onSelect={handleSelect}
            autoFocus
            required
          />
        </PopoverContent>
      </Popover>
    </div>
  )
}

export { DatePicker }

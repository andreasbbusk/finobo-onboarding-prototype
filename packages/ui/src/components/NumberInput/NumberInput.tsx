import { NumberField } from '@base-ui/react/number-field'
import { useEffect, useEffectEvent, useId, useRef, useState } from 'react'

import { cn } from '../../utils/cn'
import { ErrorText } from '../FormField/FormField'
import { groupOnChange, groupOnPaste } from '../../utils/number-grouping'

export interface NumberInputProps {
  value: number | null
  unit: string
  min: number
  max: number
  maxFractionDigits?: number
  locale?: string
  rangeError?: { tooLow: (limit: string) => string; tooHigh: (limit: string) => string }
  error?: string
  onChange: (value: number | null) => void
  onOutOfRangeChange?: (outOfRange: boolean) => void
}

type Bound = 'min' | 'max'

interface Entry {
  draft: number | null
  bound: Bound | null
  committed: number | null
}

function applyIncomingValue(entry: Entry, value: number | null): Entry {
  if (value === entry.committed) return entry
  if (value === null && entry.bound !== null) return { ...entry, committed: null }
  return { draft: value, bound: null, committed: value }
}

function rangeMessage(
  bound: Bound,
  rangeError: NonNullable<NumberInputProps['rangeError']>,
  min: number,
  max: number,
  locale: string,
  maxFractionDigits: number,
  unit: string,
) {
  const amount = new Intl.NumberFormat(locale, {
    maximumFractionDigits: maxFractionDigits,
  }).format(bound === 'min' ? min : max)
  const limit = `${amount} ${unit}`
  return bound === 'min' ? rangeError.tooLow(limit) : rangeError.tooHigh(limit)
}

/** Remounting with a new `key` clears an out-of-range draft. */
export function NumberInput({
  value,
  unit,
  min,
  max,
  maxFractionDigits = 0,
  locale = 'da',
  rangeError,
  error: formError,
  onChange,
  onOutOfRangeChange,
}: NumberInputProps) {
  const errorId = useId()
  const inputRef = useRef<HTMLInputElement>(null)
  const [entry, setEntry] = useState<Entry>(() => ({
    draft: value,
    bound: null,
    committed: value,
  }))
  const reportOutOfRange = useEffectEvent((next: boolean) => onOutOfRangeChange?.(next))
  const shown = applyIncomingValue(entry, value)
  if (shown !== entry) setEntry(shown)
  const outOfRange = shown.bound !== null
  useEffect(() => {
    reportOutOfRange(outOfRange)
  }, [outOfRange])

  function change(next: number | null) {
    const pastLimit = next !== null && (next < min || next > max)
    if (pastLimit && rangeError) {
      setEntry((current) => ({ ...current, draft: next, bound: next < min ? 'min' : 'max' }))
      onChange(null)
      return
    }
    setEntry((current) => ({ ...current, draft: next, bound: null }))
    onChange(next)
  }

  const rangeText =
    shown.bound && rangeError
      ? rangeMessage(shown.bound, rangeError, min, max, locale, maxFractionDigits, unit)
      : null
  const error = rangeText ?? formError ?? null

  return (
    <NumberField.Root
      value={shown.draft}
      min={min}
      max={max}
      allowOutOfRange={rangeError !== undefined}
      // The error's margin cancels this gap while it is shut, as in a FormField.
      className="flex flex-col gap-[var(--field-gap,0.625rem)]"
      locale={locale}
      format={{ maximumFractionDigits: maxFractionDigits }}
      onValueChange={(next) => change(next)}
    >
      <NumberField.Group
        onClick={() => inputRef.current?.focus()}
        // The ring takes the error's colour, so a focused field with an error is one outline, not two.
        className={cn(
          'border-input bg-card has-[input[aria-invalid=true]]:border-destructive flex h-12 cursor-text items-center gap-2 rounded-2xl border px-3.5 has-[input:focus-visible]:ring-2 has-[input:focus-visible]:ring-offset-2',
          error
            ? 'has-[input:focus-visible]:ring-destructive'
            : 'has-[input:focus-visible]:ring-ring',
        )}
      >
        <NumberField.Input
          ref={inputRef}
          aria-invalid={error ? true : undefined}
          aria-errormessage={error ? errorId : undefined}
          inputMode={maxFractionDigits > 0 ? 'decimal' : 'numeric'}
          onChange={(event) => {
            // A decimal field is left alone: its `.` could be a decimal point typed the English way.
            if (maxFractionDigits === 0) groupOnChange(event, locale)
          }}
          onPaste={(event) => {
            if (maxFractionDigits === 0) groupOnPaste(event, locale)
          }}
          className="text-h5 text-foreground h-full min-w-0 flex-1 bg-transparent font-semibold tabular-nums outline-none"
        />
        <span className="text-small text-muted-foreground shrink-0 font-medium">{unit}</span>
      </NumberField.Group>
      <ErrorText id={errorId} role={rangeText ? 'alert' : undefined} className="text-pretty pt-1">
        {error}
      </ErrorText>
    </NumberField.Root>
  )
}

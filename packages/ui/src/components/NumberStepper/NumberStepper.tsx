import { NumberField } from '@base-ui/react/number-field'
import { Minus, Plus } from 'lucide-react'
import { useId, useState } from 'react'

import { cn } from '../../utils/cn'
import { Collapse } from '../Collapse/Collapse'
import { IconButton } from '../IconButton/IconButton'
import { groupOnChange, groupOnPaste, textAfterPaste } from '../../utils/number-grouping'

// The ::after is a centred touch-sized square: an inset would start inside the 1px border and fall 2px short.
const STEP_BUTTON =
  'relative size-9 after:absolute after:top-1/2 after:left-1/2 after:size-touch after:-translate-1/2'

/** Moves to the next step on the grid, so an off-grid value snaps instead of keeping its remainder. */
function nudge(value: number, direction: 1 | -1, step: number) {
  return direction === 1
    ? Math.ceil((value + 1) / step) * step
    : Math.floor((value - 1) / step) * step
}

export interface NumberStepperProps {
  label: string
  /** A line under the label, read out with the field. */
  description?: string
  value: number | null
  unit: string
  min: number
  max: number
  /** The grid the buttons move along. Typed values may fall between steps. */
  step: number
  /** Shown while `value` is null. */
  placeholder: string
  decreaseLabel: string
  increaseLabel: string
  /** Number formatting, Danish by default. */
  locale?: string
  /** Says what to enter. Marks the field and is read with it. */
  error?: string
  /** Locks the field and both buttons, and drops the underline that invites typing. */
  disabled?: boolean
  /** Null when the field is cleared, so a form never keeps an amount the field no longer shows. */
  onChange: (value: number | null) => void
}

export function NumberStepper({
  label,
  description,
  value,
  unit,
  min,
  max,
  step,
  placeholder,
  decreaseLabel,
  increaseLabel,
  locale = 'da',
  error,
  disabled = false,
  onChange,
}: NumberStepperProps) {
  const labelId = useId()
  const errorId = useId()
  const unitId = useId()
  const descriptionId = useId()
  const clamp = (next: number) => Math.min(max, Math.max(min, next))
  const format = (next: number): string => new Intl.NumberFormat(locale).format(next)
  // The text in the field while it has focus: the sizer must follow it, or a longer number is cropped.
  const [draft, setDraft] = useState<string | null>(null)

  return (
    <fieldset className="min-w-0">
      <legend id={labelId} className="text-body text-foreground font-medium">
        {label}
      </legend>
      {description ? (
        <p id={descriptionId} className="text-caption text-muted-foreground mt-1">
          {description}
        </p>
      ) : null}
      <NumberField.Root
        value={value}
        min={min}
        max={max}
        step={step}
        // Arrow keys snap to the same grid as the buttons, Shift+arrow included (its default is 10).
        largeStep={step}
        snapOnStep
        locale={locale}
        allowOutOfRange
        disabled={disabled}
        className={cn(
          'border-input mt-3 flex h-12 items-center justify-between gap-2 rounded-2xl border px-1.5 has-[input:focus-visible]:ring-2 has-[input:focus-visible]:ring-offset-2',
          error
            ? 'border-destructive has-[input:focus-visible]:ring-destructive'
            : 'has-[input:focus-visible]:ring-ring',
        )}
        onValueChange={(next, details) => {
          if (next === null) {
            if (details.reason === 'input-clear') onChange(null)
            return
          }
          if (details.reason === 'input-blur') onChange(clamp(next))
          // An in-range number counts while it is typed, so a form's submit is live before the field blurs: on a
          // phone the first tap would otherwise only close the keyboard. Out-of-range text waits for the blur's clamp.
          if (details.reason === 'input-change' && next >= min && next <= max) onChange(next)
          // An arrow key steps like the buttons; the text then follows `value`, so the draft goes.
          if (details.reason === 'keyboard') {
            onChange(clamp(next))
            setDraft(null)
          }
          // Base UI writes a paste it handles without a change event, so the draft takes it here.
          if (details.reason === 'input-paste' && details.event.target instanceof HTMLInputElement)
            setDraft(
              textAfterPaste(
                details.event.target,
                details.event.clipboardData?.getData('text/plain') ?? '',
              ),
            )
        }}
      >
        <IconButton
          variant="outline"
          aria-label={decreaseLabel}
          disabled={disabled || value === null || value <= min}
          onClick={() => value !== null && onChange(clamp(nudge(value, -1, step)))}
          className={STEP_BUTTON}
        >
          <Minus size={18} strokeWidth={2} aria-hidden />
        </IconButton>
        <label
          className={cn(
            'group text-h5 flex h-full min-w-0 flex-1 items-center justify-center gap-1.5',
            !disabled && 'cursor-text',
          )}
        >
          <span
            className={cn(
              'inline-grid min-w-0 border-b-[1.5px] border-dotted',
              disabled
                ? 'border-transparent'
                : 'border-muted-foreground group-hover:border-foreground group-focus-within:border-foreground group-hover:border-solid group-focus-within:border-solid',
            )}
          >
            <span
              aria-hidden
              className="invisible col-start-1 row-start-1 font-semibold whitespace-pre tabular-nums"
            >
              {(draft ?? (value === null ? '' : format(value))) || placeholder}
            </span>
            <NumberField.Input
              aria-labelledby={`${labelId} ${unitId}`}
              aria-describedby={
                [description && descriptionId, error && errorId].filter(Boolean).join(' ') ||
                undefined
              }
              aria-invalid={error ? true : undefined}
              inputMode="numeric"
              size={1}
              // Nothing longer than the formatted max can be valid, and it would overflow the field.
              maxLength={Number.isFinite(max) ? format(max).length : undefined}
              placeholder={placeholder}
              onFocus={(event) => {
                const input = event.currentTarget
                requestAnimationFrame(() => input.select())
              }}
              onChange={(event) => {
                groupOnChange(event, locale)
                setDraft(event.currentTarget.value)
              }}
              onPaste={(event) => groupOnPaste(event, locale)}
              onBlur={() => setDraft(null)}
              onKeyDown={(event) => {
                if (event.key === 'Enter') event.currentTarget.blur()
              }}
              className="text-foreground placeholder:text-placeholder col-start-1 row-start-1 w-full min-w-0 bg-transparent text-center font-semibold tabular-nums outline-none placeholder:font-medium"
            />
          </span>
          <span id={unitId} className="text-muted-foreground font-medium">
            {unit}
          </span>
        </label>
        <IconButton
          variant="outline"
          aria-label={increaseLabel}
          disabled={disabled || (value !== null && value >= max)}
          onClick={() => onChange(clamp(nudge(value ?? 0, 1, step)))}
          className={STEP_BUTTON}
        >
          <Plus size={18} strokeWidth={2} aria-hidden />
        </IconButton>
      </NumberField.Root>
      <Collapse show={Boolean(error)}>
        <p id={errorId} className="text-destructive pt-2.5 text-xs text-pretty">
          {error}
        </p>
      </Collapse>
    </fieldset>
  )
}

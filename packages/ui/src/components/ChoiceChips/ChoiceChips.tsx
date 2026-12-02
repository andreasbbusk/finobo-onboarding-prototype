import { Checkbox } from '@base-ui/react/checkbox'
import { CheckboxGroup } from '@base-ui/react/checkbox-group'
import { Radio } from '@base-ui/react/radio'
import { RadioGroup } from '@base-ui/react/radio-group'
import { Check } from 'lucide-react'
import { type ReactNode, useId } from 'react'

import { cn } from '../../utils/cn'
import { Collapse } from '../Collapse/Collapse'

interface SingleChoice<T extends string> {
  multiple?: false
  value: T | null
  onChange: (value: T) => void
}

interface MultipleChoice<T extends string> {
  multiple: true
  value: readonly T[]
  onChange: (value: T[]) => void
}

export type ChoiceChipsProps<T extends string> = {
  label: string
  description?: string
  /** Says what to pick. Marks every option and is read with the group. */
  error?: string
  options: readonly { value: T; label: string; icon?: ReactNode; disabled?: boolean }[]
  variant?: keyof typeof VARIANTS
} & (SingleChoice<T> | MultipleChoice<T>)

const VARIANTS = {
  // From lg the chips share one row, whatever their number.
  chips: {
    group: 'grid grid-cols-2',
    option: 'h-12 justify-center gap-2',
  },
  list: { group: 'flex flex-col', option: 'min-h-14 gap-3 px-4 py-2' },
  tiles: { group: 'grid grid-cols-3', option: 'h-18 flex-col justify-center gap-1.5' },
}

const optionClass = (variant: keyof typeof VARIANTS, invalid: boolean) =>
  cn(
    'group text-small text-foreground border-input hover:bg-secondary/8 data-checked:border-secondary data-checked:bg-secondary data-checked:text-secondary-foreground flex cursor-pointer items-center rounded-2xl border font-medium select-none text-pretty transition-[color,background-color,border-color,scale] duration-150 ease-out press data-checked:font-semibold has-focus-visible:ring-2 has-focus-visible:ring-offset-2 data-disabled:cursor-not-allowed data-disabled:opacity-50 data-disabled:hover:bg-transparent [&>svg]:shrink-0 [&>svg]:text-sage data-checked:[&>svg]:text-secondary-foreground',
    VARIANTS[variant].option,
    invalid
      ? 'border-destructive has-focus-visible:ring-destructive'
      : 'has-focus-visible:ring-ring',
  )

export function ChoiceChips<T extends string>(props: ChoiceChipsProps<T>) {
  const { label, description, error, options, variant = 'chips' } = props
  const descriptionId = useId()
  const errorId = useId()
  const list = variant === 'list'
  const groupClass = cn('mt-3 gap-2', VARIANTS[variant].group)
  const describedBy = [description && descriptionId, error && errorId].filter(Boolean).join(' ')

  return (
    <fieldset aria-describedby={describedBy || undefined} className="min-w-0">
      <legend className="text-body text-foreground font-medium">{label}</legend>
      {description ? (
        <p id={descriptionId} className="text-caption text-muted-foreground mt-1">
          {description}
        </p>
      ) : null}
      {props.multiple ? (
        <CheckboxGroup
          value={[...props.value]}
          onValueChange={(value) => props.onChange(value as T[])}
          aria-invalid={error ? true : undefined}
          className={groupClass}
        >
          {options.map((option) => (
            <Checkbox.Root
              key={option.value}
              value={option.value}
              disabled={option.disabled}
              className={optionClass(variant, Boolean(error))}
            >
              {option.icon}
              {option.label}
              {list ? <ChipMark /> : null}
            </Checkbox.Root>
          ))}
        </CheckboxGroup>
      ) : (
        <RadioGroup
          value={props.value ?? ''}
          onValueChange={(value) => props.onChange(value as T)}
          aria-invalid={error ? true : undefined}
          className={groupClass}
        >
          {options.map((option) => (
            <Radio.Root
              key={option.value}
              value={option.value}
              disabled={option.disabled}
              className={optionClass(variant, Boolean(error))}
            >
              {option.icon}
              {option.label}
              {list ? <ChipMark /> : null}
            </Radio.Root>
          ))}
        </RadioGroup>
      )}
      {/* The gap sits inside, so the message grows in from nothing and what is under it glides. */}
      <Collapse show={Boolean(error)}>
        <p id={errorId} className="text-destructive pt-2.5 text-xs text-pretty">
          {error}
        </p>
      </Collapse>
    </fieldset>
  )
}

function ChipMark() {
  return (
    <span className="border-input group-data-checked:bg-secondary-foreground ml-auto grid size-5 shrink-0 place-items-center rounded-full border transition-colors duration-150 group-data-checked:border-transparent">
      <Check
        size={12}
        strokeWidth={3}
        aria-hidden
        // Lands with the chip's 150ms fill, from a scale that still reads as the mark.
        className="text-secondary scale-60 opacity-0 blur-[2px] transition-[scale,opacity,filter] duration-150 ease-out-strong group-data-checked:scale-100 group-data-checked:opacity-100 group-data-checked:blur-none motion-reduce:scale-100"
      />
    </span>
  )
}

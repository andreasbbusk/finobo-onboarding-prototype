import { ChoiceChips, FormField, HelperText, Label, NumberInput } from '@finobo/ui'
import { useState } from 'react'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import {
  isCategoryFull,
  isEstimated,
  isRegisterGap,
  type Loan,
  LOAN_FIELDS,
  type LoanField,
  LOAN_NUMBER_RANGES,
  missingFields,
  type LoanKind,
  type OtherLoanCategory,
} from '../../../lib/loans'
import {
  CHOICE_FIELDS,
  type ChoiceField,
  fieldMissing,
  isChoiceField,
  NUMBER_FIELDS,
  type NumberField,
} from './loan-copy'
import { scrollToLoanField } from './loan-focus'
import { SaveLoan } from './SaveLoan'

interface LoanFieldsProps {
  kind: LoanKind
  index: number
  loan: Loan
  loans: readonly Loan[]
  onChange: (patch: Partial<Loan>) => void
  onSave: () => void
}

export function LoanFields({ kind, onChange, onSave, ...part }: LoanFieldsProps) {
  const fields = LOAN_FIELDS[kind]
  // What the last tap on save found empty. Only those are marked, so typing never adds a warning.
  const [flagged, setFlagged] = useState<readonly LoanField[]>([])
  const [pastLimit, setPastLimit] = useState<ReadonlySet<LoanField>>(() => new Set())
  const empty = missingFields(part.loan).filter((field) => !pastLimit.has(field))
  const shown = flagged.filter((field) => empty.includes(field))
  const errorFor = (field: LoanField) => (shown.includes(field) ? fieldMissing(field) : undefined)

  function save() {
    setFlagged(empty)
    const firstEmpty = fields.find((field) => empty.includes(field))
    if (firstEmpty) {
      scrollToLoanField(firstEmpty)
      return
    }
    const outOfRange = fields.find((field) => pastLimit.has(field))
    if (outOfRange)
      document.querySelector<HTMLElement>(`[data-loan-field="${outOfRange}"] input`)?.focus()
    else onSave()
  }

  function markOutOfRange(field: LoanField, outOfRange: boolean) {
    setPastLimit((current) => {
      if (current.has(field) === outOfRange) return current
      const next = new Set(current)
      if (outOfRange) next.add(field)
      else next.delete(field)
      return next
    })
  }

  // gap-5 between questions against the 12px inside one, so each label stays with its own answer.
  return (
    <div className="flex flex-col gap-5">
      {fields.map((field) => (
        <div key={field} data-loan-field={field}>
          {isChoiceField(field) ? (
            <LoanChoice field={field} error={errorFor(field)} onChange={onChange} {...part} />
          ) : (
            <LoanNumber
              field={field}
              loan={part.loan}
              error={errorFor(field)}
              onChange={(value) => onChange({ [field]: value })}
              onOutOfRangeChange={(outOfRange) => markOutOfRange(field, outOfRange)}
            />
          )}
        </div>
      ))}
      <p className="text-caption text-muted-foreground text-pretty">
        {m.onboarding_debt_estimate_note()}
      </p>
      <SaveLoan missing={shown} onSave={save} />
    </div>
  )
}

function LoanChoice({
  field,
  index,
  loan,
  loans,
  error,
  onChange,
}: Pick<LoanFieldsProps, 'index' | 'loan' | 'loans' | 'onChange'> & {
  field: ChoiceField
  error?: string
}) {
  const { label, options } = CHOICE_FIELDS[field]
  const chips = options.map(([value, text]) => ({
    value,
    label: text(),
    // Only the other categories have a limit of their own, so the field check makes the cast hold.
    disabled: field === 'otherCategory' && isCategoryFull(value as OtherLoanCategory, loans, index),
  }))
  return (
    <ChoiceChips
      label={label()}
      description={isRegisterGap(loan, field) ? m.onboarding_debt_register_gap() : undefined}
      options={chips}
      value={loan[field]}
      error={error}
      onChange={(value) => onChange({ [field]: value })}
    />
  )
}

function LoanNumber({
  field,
  loan,
  error,
  onChange,
  onOutOfRangeChange,
}: {
  field: NumberField
  loan: Loan
  error?: string
  onChange: (value: number | null) => void
  onOutOfRangeChange: (outOfRange: boolean) => void
}) {
  const { label, hint, unit } = NUMBER_FIELDS[field]
  return (
    <FormField className="gap-3">
      <div className="flex flex-col gap-1">
        <div className="flex items-baseline justify-between gap-3">
          <Label className="text-body font-medium">{label()}</Label>
          {isEstimated(loan, field) && (
            <span className="text-caption text-muted-foreground font-medium">
              {m.onboarding_debt_estimated()}
            </span>
          )}
        </div>
        <HelperText className="text-caption">{hint()}</HelperText>
      </div>
      <NumberInput
        value={loan[field]}
        unit={unit()}
        {...LOAN_NUMBER_RANGES[field]}
        locale={getLocale()}
        rangeError={{
          tooLow: (limit) => m.onboarding_debt_number_min({ limit }),
          tooHigh: (limit) => m.onboarding_debt_number_max({ limit }),
        }}
        error={error}
        onChange={onChange}
        onOutOfRangeChange={onOutOfRangeChange}
      />
    </FormField>
  )
}

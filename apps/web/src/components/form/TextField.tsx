import { ErrorText, FormField, Input, Label } from '@finobo/ui'
import type { InputHTMLAttributes, ReactNode } from 'react'

interface TextFieldProps {
  id: string
  name?: string
  label: string
  value: string
  onChange: (value: string) => void
  onBlur?: () => void
  type?: InputHTMLAttributes<HTMLInputElement>['type']
  autoComplete?: string
  inputMode?: InputHTMLAttributes<HTMLInputElement>['inputMode']
  autoCapitalize?: InputHTMLAttributes<HTMLInputElement>['autoCapitalize']
  spellCheck?: boolean
  hasError?: boolean
  errorMessage?: string
  /** Visually hide the label while keeping it available to screen readers. */
  srOnlyLabel?: boolean
  /** Rendered beside the label (e.g. a "Forgot password?" link). */
  labelAdornment?: ReactNode
  className?: string
}

export function TextField({
  id,
  name,
  label,
  value,
  onChange,
  onBlur,
  type = 'text',
  autoComplete,
  inputMode,
  autoCapitalize,
  spellCheck,
  hasError = false,
  errorMessage,
  srOnlyLabel = false,
  labelAdornment,
  className,
}: TextFieldProps) {
  return (
    <FormField className={className} invalid={hasError}>
      {labelAdornment ? (
        <div className="flex items-center justify-between">
          <Label className={srOnlyLabel ? 'sr-only' : undefined}>{label}</Label>
          {labelAdornment}
        </div>
      ) : (
        <Label className={srOnlyLabel ? 'sr-only' : undefined}>{label}</Label>
      )}
      <Input
        id={id}
        name={name ?? id}
        type={type}
        autoComplete={autoComplete}
        inputMode={inputMode}
        autoCapitalize={autoCapitalize}
        spellCheck={spellCheck}
        value={value}
        onBlur={onBlur}
        onChange={(e) => onChange(e.target.value)}
      />
      {hasError && errorMessage ? <ErrorText>{errorMessage}</ErrorText> : null}
    </FormField>
  )
}

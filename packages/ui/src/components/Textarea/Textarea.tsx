import { Field } from '@base-ui/react/field'
import * as React from 'react'
import { cn } from '../../utils/cn'

export interface TextareaProps extends React.TextareaHTMLAttributes<HTMLTextAreaElement> {
  hasError?: boolean
}

const Textarea = React.forwardRef<HTMLTextAreaElement, TextareaProps>(
  (
    {
      className,
      hasError,
      id,
      name,
      disabled,
      value,
      defaultValue,
      'aria-describedby': describedBy,
      ...props
    },
    ref,
  ) => {
    return (
      // Field.Control is typed for an input, so only the props the field reads go on it: the rest
      // are textarea attributes and handlers, which Base UI merges in from the render element.
      <Field.Control
        id={id}
        name={name}
        disabled={disabled}
        value={value}
        defaultValue={defaultValue}
        aria-describedby={describedBy}
        className={cn(
          // 16px at every width: iOS Safari zooms the page when a focused field is smaller.
          'flex min-h-24 w-full rounded-2xl border border-input bg-card px-3 py-2 text-body text-foreground',
          'font-medium placeholder:font-normal placeholder:text-placeholder',
          'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
          'disabled:cursor-not-allowed disabled:opacity-50',
          'resize-y',
          'aria-invalid:border-destructive aria-invalid:focus-visible:ring-destructive',
          className,
        )}
        aria-invalid={hasError || undefined}
        render={<textarea ref={ref} {...props} />}
      />
    )
  },
)
Textarea.displayName = 'Textarea'

export { Textarea }

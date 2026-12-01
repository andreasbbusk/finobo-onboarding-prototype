import { Field } from '@base-ui/react/field'
import { createContext, use, type ComponentProps } from 'react'
import { cn, type StringClassName } from '../../utils/cn'

/**
 * Base UI's field parts throw outside `Field.Root`. Label, HelperText and ErrorText read this to
 * wire themselves into the field inside a FormField and stay plain elements anywhere else.
 */
const InFormField = createContext(false)

export function useInFormField() {
  return use(InFormField)
}

/**
 * Stacks label, control, helper text and error message. The label points at the control, and
 * the control is described by the helper and error text, without ids from the caller.
 */
function FormField({ className, ...props }: StringClassName<Field.Root.Props>) {
  return (
    <InFormField value>
      <Field.Root className={cn('flex flex-col gap-2.5', className)} {...props} />
    </InFormField>
  )
}

const helperClass = 'text-xs text-muted-foreground'

/** Small helper text rendered below a form control. */
function HelperText({ className, ...props }: ComponentProps<'p'>) {
  const inField = useInFormField()
  const Part = inField ? Field.Description : 'p'
  return <Part className={cn(helperClass, className)} {...props} />
}

const errorClass = 'text-xs text-destructive'

/** Error message rendered below a form control. Inside a FormField the control is described by it. */
function ErrorText({ className, ...props }: ComponentProps<'p'>) {
  const inField = useInFormField()
  if (!inField) return <p role="alert" className={cn(errorClass, className)} {...props} />
  return (
    <Field.Error
      match
      role="alert"
      render={<p />}
      className={cn(errorClass, className)}
      {...props}
    />
  )
}

export { ErrorText, FormField, HelperText }

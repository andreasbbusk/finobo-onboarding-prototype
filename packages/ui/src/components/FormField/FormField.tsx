import { Field } from '@base-ui/react/field'
import { AnimatePresence, motion, type Variants } from 'motion/react'
import { createContext, use, type ComponentProps } from 'react'
import { cn, type StringClassName } from '../../utils/cn'
import { expand } from '../../utils/motion'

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
      <Field.Root
        className={cn('flex flex-col gap-(--field-gap) [--field-gap:--spacing(2.5)]', className)}
        {...props}
      />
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

// overflow-hidden: the message grows in from nothing, so the controls under it glide down instead of jumping.
const errorClass = 'text-xs text-destructive overflow-hidden'
// The margin cancels the field's gap while shut, so the gap grows with the message instead of jumping in ahead of it.
// A field that changes its gap sets --field-gap, not gap-*.
const errorVariants: Variants = {
  hidden: { ...expand.hidden, marginTop: 'calc(var(--field-gap, 0px) * -1)' },
  visible: { ...expand.visible, marginTop: 0 },
  exit: { ...expand.exit, marginTop: 'calc(var(--field-gap, 0px) * -1)' },
}
const errorMotion = { initial: 'hidden', animate: 'visible', variants: errorVariants } as const

// Motion owns these four handlers on a motion element, with a different signature.
type ErrorTextProps = Omit<
  ComponentProps<'p'>,
  'onAnimationStart' | 'onDrag' | 'onDragStart' | 'onDragEnd'
>

/**
 * Error message rendered below a form control. Inside a FormField the control is described by it.
 * Always rendered, with the message as its children: empty children fold it shut, which a caller
 * that unmounts it could not. The presence wrapper starts the grow-in afresh: an ancestor's
 * `initial={false}` would otherwise be handed down and show the message at full height at once.
 */
function ErrorText({ className, children, ...props }: ErrorTextProps) {
  const inField = useInFormField()
  return (
    <AnimatePresence>
      {children ? (
        inField ? (
          <Field.Error
            match
            role="alert"
            render={<motion.p {...errorMotion} />}
            className={cn(errorClass, className)}
            {...props}
          >
            {children}
          </Field.Error>
        ) : (
          <motion.p role="alert" {...errorMotion} className={cn(errorClass, className)} {...props}>
            {children}
          </motion.p>
        )
      ) : null}
    </AnimatePresence>
  )
}

export { ErrorText, FormField, HelperText }

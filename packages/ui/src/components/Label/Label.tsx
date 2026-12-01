import { Field } from '@base-ui/react/field'
import type { ComponentProps, ReactNode } from 'react'
import { cn } from '../../utils/cn'
import { useInFormField } from '../FormField/FormField'

type LabelProps = ComponentProps<'label'> & {
  required?: boolean
  children?: ReactNode
}

/**
 * Inside a FormField it points at a Base UI control (Input, Textarea, Select, Slider) by itself.
 * Any other control, or a Label outside a FormField, needs `htmlFor`.
 */
function Label({ className, required, children, ...props }: LabelProps) {
  const Part = useInFormField() ? Field.Label : 'label'
  return (
    <Part
      className={cn(
        'text-sm font-body font-semibold text-foreground leading-none',
        'peer-disabled:cursor-not-allowed peer-disabled:opacity-70',
        className,
      )}
      {...props}
    >
      {children}
      {required && (
        <span className="ml-0.5 text-destructive" aria-hidden>
          *
        </span>
      )}
    </Part>
  )
}

export { Label }
export type { LabelProps }

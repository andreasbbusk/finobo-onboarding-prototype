import { Switch as SwitchPrimitive } from '@base-ui/react/switch'
import { cn, type StringClassName } from '../../utils/cn'

function Switch({ className, ...props }: StringClassName<SwitchPrimitive.Root.Props>) {
  return (
    <SwitchPrimitive.Root
      className={cn(
        'peer inline-flex h-6 w-11 shrink-0 cursor-pointer items-center rounded-pill',
        'border-2 border-transparent transition-colors duration-150',
        'bg-track data-checked:bg-primary',
        'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
        'disabled:cursor-not-allowed disabled:opacity-50',
        'data-disabled:cursor-not-allowed data-disabled:opacity-50',
        className,
      )}
      {...props}
    >
      <SwitchPrimitive.Thumb
        className={cn(
          'pointer-events-none block h-5 w-5 rounded-pill bg-card shadow-sm',
          'transition-transform duration-150',
          'translate-x-0 data-checked:translate-x-5',
        )}
      />
    </SwitchPrimitive.Root>
  )
}

export { Switch }

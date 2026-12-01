import { Radio } from '@base-ui/react/radio'
import { RadioGroup as RadioGroupPrimitive } from '@base-ui/react/radio-group'
import { cn, type StringClassName } from '../../utils/cn'

function RadioGroup({
  className,
  orientation = 'vertical',
  ...props
}: StringClassName<RadioGroupPrimitive.Props> & { orientation?: 'horizontal' | 'vertical' }) {
  return (
    <RadioGroupPrimitive
      className={cn(
        'flex gap-2',
        orientation === 'horizontal' ? 'flex-row' : 'flex-col',
        className,
      )}
      {...props}
    />
  )
}

function RadioGroupItem({ className, ...props }: Radio.Root.Props) {
  return (
    <Radio.Root
      className={cn(
        'flex aspect-square h-5 w-5 cursor-pointer items-center justify-center rounded-pill border border-input text-primary',
        'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
        'disabled:cursor-not-allowed disabled:opacity-50',
        'data-disabled:cursor-not-allowed data-disabled:opacity-50',
        className,
      )}
      {...props}
    >
      <Radio.Indicator className="flex items-center justify-center">
        <div className="h-2.5 w-2.5 rounded-pill bg-primary" />
      </Radio.Indicator>
    </Radio.Root>
  )
}

export { RadioGroup, RadioGroupItem }

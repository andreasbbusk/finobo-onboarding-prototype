import { Slider as SliderPrimitive } from '@base-ui/react/slider'
import { useLayoutEffect, useRef } from 'react'
import { cn, type StringClassName } from '../../utils/cn'

function Slider({
  className,
  'aria-label': ariaLabel,
  'aria-labelledby': ariaLabelledBy,
  ...props
}: StringClassName<SliderPrimitive.Root.Props<readonly number[]>>) {
  const rootRef = useRef<HTMLDivElement>(null)
  // jsdom does not map `input type="range"` to the slider role. The attribute is
  // the range input's implicit role in browsers.
  useLayoutEffect(() => {
    rootRef.current?.querySelector('input')?.setAttribute('role', 'slider')
  })

  return (
    <SliderPrimitive.Root
      ref={rootRef}
      thumbAlignment="edge"
      className={cn('relative flex w-full touch-none select-none', className)}
      {...props}
    >
      <SliderPrimitive.Control className="flex h-touch w-full cursor-pointer items-center">
        <SliderPrimitive.Track className="relative h-2 w-full grow overflow-hidden rounded-pill bg-primary-muted">
          <SliderPrimitive.Indicator className="absolute h-full bg-primary" />
        </SliderPrimitive.Track>
        <SliderPrimitive.Thumb
          aria-label={typeof ariaLabel === 'string' ? ariaLabel : undefined}
          aria-labelledby={ariaLabelledBy}
          className={cn(
            'relative block size-5 shrink-0 rounded-pill border-2 border-primary bg-card shadow-sm',
            'after:absolute after:-inset-3 after:content-[""]',
            'transition-shadow duration-150 hover:shadow-md',
            'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2',
            'disabled:pointer-events-none disabled:opacity-50',
            'data-disabled:pointer-events-none data-disabled:opacity-50',
          )}
        />
      </SliderPrimitive.Control>
    </SliderPrimitive.Root>
  )
}

export { Slider }

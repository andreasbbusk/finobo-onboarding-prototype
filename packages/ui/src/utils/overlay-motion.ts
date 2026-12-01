/**
 * Enter and exit for Base UI overlays.
 * `data-starting-style` and `data-ending-style` replace the Radix `data-state` keyframes.
 * Reduced motion keeps the fade and drops the scale and the slide.
 */
export const backdropMotion =
  'transition-opacity duration-150 data-starting-style:opacity-0 data-ending-style:opacity-0'

export const popupMotion = [
  'origin-(--transform-origin)',
  'transition-[opacity,scale,translate] duration-150',
  'data-starting-style:scale-95 data-starting-style:opacity-0',
  'data-ending-style:scale-95 data-ending-style:opacity-0',
  'data-[side=bottom]:data-starting-style:-translate-y-2',
  'data-[side=top]:data-starting-style:translate-y-2',
  // Important, because the side-specific translates above outrank a plain reset.
  'motion-reduce:transition-opacity motion-reduce:scale-none! motion-reduce:translate-none!',
].join(' ')

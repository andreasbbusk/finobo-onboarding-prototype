/**
 * Stacking, swipe, enter and exit for toasts. Base UI sets the `--toast-*` variables.
 * Collapsed, older toasts peek out behind the front one and shrink. Expanded, they stack with a gap.
 * Exit and swipe-away move the toast by `--slide-x` and `--slide-y`; enter runs on `translate` from
 * `@starting-style`. Reduced motion skips both, so the toast fades in and out where it stands.
 */
export const toastMotion = [
  '[--gap:0.5rem] [--peek:0.75rem] [--scale:max(0,1-var(--toast-index)*0.05)] [--shrink:calc(1-var(--scale))]',
  '[--height:var(--toast-frontmost-height,var(--toast-height))]',
  '[--offset-y:calc(var(--toast-offset-y)*-1-var(--toast-index)*var(--gap)+var(--toast-swipe-movement-y))]',
  '[--slide-x:0px] [--slide-y:0px]',
  'absolute right-0 bottom-0 w-full origin-bottom z-[calc(1000-var(--toast-index))]',
  'h-(--height) data-expanded:h-(--toast-height)',
  '[transform:translateX(calc(var(--toast-swipe-movement-x)+var(--slide-x)))_translateY(calc(var(--toast-swipe-movement-y)-var(--toast-index)*var(--peek)-var(--shrink)*var(--height)+var(--slide-y)))_scale(var(--scale))]',
  'data-expanded:[transform:translateX(calc(var(--toast-swipe-movement-x)+var(--slide-x)))_translateY(calc(var(--offset-y)+var(--slide-y)))]',
  // Bridges the gap to the toast below, so the stack stays expanded while the pointer crosses it.
  "after:absolute after:top-full after:left-0 after:h-[calc(var(--gap)+1px)] after:w-full after:content-['']",
  // Enters on `translate` from @starting-style: Base UI sets data-starting-style after the first paint,
  // and a variable set only in @starting-style does not reach the stacked transform.
  'motion-safe:starting:[translate:0_150%]',
  'motion-safe:[&[data-ending-style]:not([data-limited]):not([data-swipe-direction])]:[--slide-y:150%]',
  'motion-safe:data-ending-style:data-[swipe-direction=down]:[--slide-y:150%]',
  'motion-safe:data-ending-style:data-[swipe-direction=right]:[--slide-x:150%]',
  'motion-reduce:starting:opacity-0 data-ending-style:opacity-0 data-limited:opacity-0',
  '[transition:transform_0.4s_cubic-bezier(0.22,1,0.36,1),translate_0.4s_cubic-bezier(0.22,1,0.36,1),opacity_0.4s,height_0.15s]',
  'data-swiping:transition-none',
  'motion-reduce:[transition:opacity_0.2s]',
].join(' ')

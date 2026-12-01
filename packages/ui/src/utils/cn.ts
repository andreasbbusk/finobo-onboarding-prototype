import { type ClassValue, clsx } from 'clsx'
import { extendTailwindMerge } from 'tailwind-merge'

const TYPE_ROLES = [
  'display',
  'h1',
  'h2',
  'h3',
  'h4',
  'h5',
  'h6',
  'body',
  'small',
  'caption',
] as const

const twMerge = extendTailwindMerge({
  extend: {
    theme: {
      // Named type roles are font sizes (`text-h4`), not colours. Without this,
      // twMerge treats them as `text-*` colours and drops them next to
      // `text-foreground`.
      text: [...TYPE_ROLES],
      spacing: ['touch'],
      radius: ['pill'],
    },
  },
})

/** Merge Tailwind classes without conflicts. */
export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs))
}

/**
 * Base UI also takes `className` as a function of state, and `cn` drops functions without a
 * word. Wrappers that merge classes take a string instead.
 */
export type StringClassName<P> = Omit<P, 'className'> & { className?: string }

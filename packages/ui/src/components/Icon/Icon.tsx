import type { SVGProps } from 'react'
import { cn } from '../../utils/cn'

export interface IconProps extends SVGProps<SVGSVGElement> {
  /**
   * Pixel size applied to width and height. Overridden by an explicit
   * `width`/`height` prop or Tailwind `size-*`/`h-*`/`w-*` classes.
   */
  size?: number
  /**
   * Accessible label. When provided, the icon is exposed to assistive
   * technology as an image; otherwise it is hidden (decorative).
   */
  title?: string
}

/**
 * Base SVG wrapper for line icons. Owns the shared drawing defaults
 * (viewBox, currentColor stroke, rounded joins) so individual icons only
 * declare their path geometry as children.
 */
export function Icon({ size = 24, title, className, children, ...props }: IconProps) {
  return (
    <svg
      xmlns="http://www.w3.org/2000/svg"
      viewBox="0 0 24 24"
      width={size}
      height={size}
      fill="none"
      stroke="currentColor"
      strokeWidth={1.75}
      strokeLinecap="round"
      strokeLinejoin="round"
      className={cn(className)}
      role={title ? 'img' : undefined}
      aria-hidden={title ? undefined : true}
      aria-label={title}
      {...props}
    >
      {title ? <title>{title}</title> : null}
      {children}
    </svg>
  )
}
Icon.displayName = 'Icon'

import { BRAND } from '@finobo/brand'

type LogoVariant = 'mark' | 'lockup'

interface BrandLogoProps {
  variant?: LogoVariant
  alt?: string
  width?: number
  height?: number
  className?: string
}

/** Public URL paths into this app's own `public/brand/` directory. The files
 * are placed there by the `sync-brand` script — they are referenced by URL, not
 * imported, so the browser serves and caches them as static assets. */
const LOGO_SRC: Record<LogoVariant, string> = {
  mark: '/brand/finobo-mark.svg',
  lockup: '/brand/finobo-lockup.svg',
}

/** Intrinsic SVG dimensions (from each file's `viewBox`), used as the
 * width/height attributes so the browser reserves the correct aspect ratio and
 * avoids layout shift. On-screen size is controlled via `className` (e.g.
 * `h-7 w-auto`). Vector logos are served as-is. */
const LOGO_SIZE: Record<LogoVariant, { width: number; height: number }> = {
  mark: { width: 2192, height: 1664 },
  lockup: { width: 1351, height: 645 },
}

export function BrandLogo({
  variant = 'lockup',
  alt = BRAND.logoAlt,
  width,
  height,
  className,
}: BrandLogoProps) {
  const size = LOGO_SIZE[variant]

  return (
    <img
      src={LOGO_SRC[variant]}
      alt={alt}
      width={width ?? size.width}
      height={height ?? size.height}
      className={className}
      decoding="async"
    />
  )
}

export default BrandLogo

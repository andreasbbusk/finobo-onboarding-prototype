/** Raw token values as JS constants for use outside CSS contexts.
 *
 * Source: Finobo Brand 2.0 (paper.design). Full Montserrat is the platform
 * typeface, decided 18 Sep 2026. */

export const colors = {
  cream: '#F4EBE4',
  ink: '#354055',
  inkMuted: '#5C564F',
  actionCoral: '#C23543',
  brandCoral: '#E94B5B',
  coralWash: '#FDEEF0',
  sage: '#547340',
  sageWash: '#E4EEDC',
  scoreRod: '#5A242C',
  gold: '#A66900',
  control: '#66605C',
  placeholder: '#79736F',
  rule: '#E8DDD4',
  chrome: '#E0E0E0',
  destructive: '#B62A1F',
  white: '#FFFFFF',
} as const

/**
 * HSL values as "H S% L%" strings (no hsl() wrapper).
 * Plug into CSS: `hsl(var(--primary))` after setting `--primary: ${hsl.primary}`.
 *
 * `destructive` and `warning` keep decimals so they resolve to exactly #B62A1F
 * and #A66900. Rounding `warning` to "38 100% 33%" yields #A86B00 at 4.40:1 on
 * white, which fails AA. See tokens.css.
 */
export const hsl = {
  background: '26 42% 93%',
  foreground: '219 23% 27%',
  card: '0 0% 100%',
  cardForeground: '219 23% 27%',
  primary: '354 57% 48.5%',
  primaryHover: '354 54% 45%',
  primaryActive: '354 54% 39%',
  primarySubtle: '0 0% 100%',
  primaryMuted: '355 57% 85%',
  primaryForeground: '0 0% 100%',
  secondary: '219 23% 27%',
  secondaryForeground: '0 0% 100%',
  destructive: '4.2 70.9% 41.8%',
  destructiveForeground: '0 0% 100%',
  muted: '22 9% 82%',
  mutedForeground: '22 5% 38%',
  placeholder: '24 4.3% 45.5%',
  track: '231 4% 61%',
  accent: '219 23% 27%',
  accentForeground: '0 0% 100%',
  border: '22 5% 38%',
  input: '22 5% 38%',
  ring: '219 23% 27%',
  success: '96.5 28.5% 35.1%',
  successForeground: '0 0% 100%',
  warning: '38 100% 32.5%',
  warningForeground: '0 0% 100%',
} as const

export const fontFamily = {
  heading: '"Montserrat", sans-serif',
  body: '"Montserrat", sans-serif',
  display: '"Montserrat", sans-serif',
  numeric: '"Montserrat", sans-serif',
} as const

export const fontWeight = {
  headingSemibold: 600,
  headingBold: 700,
  display: 700,
  body: 400,
  bodySemibold: 600,
  button: 600,
} as const

export const shadow = {
  card: '0 4px 20px 0 rgb(53 64 85 / 0.08)',
  sm: '0 1px 4px 0 rgb(53 64 85 / 0.06)',
  md: '0 4px 20px 0 rgb(53 64 85 / 0.08)',
} as const

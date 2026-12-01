import { z } from 'zod'

/**
 * Danish subscriber number in strict E.164 form: +45 followed by 8 digits,
 * first digit 2-9 (the Danish numbering plan reserves 0x/1x prefixes).
 * Contracts accept exactly one canonical format so the API can forward the
 * value to the SMS provider verbatim; clients normalize user input first via
 * normalizeDanishPhone().
 */
export const DANISH_PHONE_E164_REGEX = /^\+45[2-9][0-9]{7}$/

export const danishPhoneSchema = z.string().trim().regex(DANISH_PHONE_E164_REGEX)

/**
 * Best-effort normalization to canonical +45XXXXXXXX: strips separators,
 * converts 0045/45 international prefixes, prepends +45 to a bare 8-digit
 * national number. Returns the cleaned input unchanged when it cannot be
 * normalized — danishPhoneSchema rejects it downstream.
 */
export function normalizeDanishPhone(input: string): string {
  const cleaned = input.replace(/[\s\-().]/g, '')
  if (/^\d{8}$/.test(cleaned)) return `+45${cleaned}`
  if (/^0045\d{8}$/.test(cleaned)) return `+45${cleaned.slice(4)}`
  if (/^45\d{8}$/.test(cleaned)) return `+${cleaned}`
  return cleaned
}

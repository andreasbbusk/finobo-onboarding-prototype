/** Empty-field hint. Dates are day/month/year. */
export const DATE_PLACEHOLDER = 'dd/mm/åååå'

const DATE_PATTERN = /^(\d{1,2})[./-](\d{1,2})[./-](\d{4})$/
const COMPACT_PATTERN = /^(\d{2})(\d{2})(\d{4})$/
const PART_LENGTHS = [2, 2, 4]

/** Longest text that can be a date: `dd/mm/yyyy`. */
export const DATE_MAX_LENGTH = 10

/** Canonical numeric date, for example `06/10/2026`. */
export function formatDate(date: Date): string {
  const day = String(date.getDate()).padStart(2, '0')
  const month = String(date.getMonth() + 1).padStart(2, '0')
  const year = String(date.getFullYear())
  return `${day}/${month}/${year}`
}

/**
 * Parse a numeric date. Separators may be `.`, `/`, or `-`, or left out when
 * all eight digits are written (`06102026`). The order is always day, month,
 * year.
 */
export function parseDate(text: string): Date | undefined {
  const trimmed = text.trim()
  const match = DATE_PATTERN.exec(trimmed) ?? COMPACT_PATTERN.exec(trimmed)
  if (!match) return undefined

  const day = Number(match[1])
  const month = Number(match[2])
  const year = Number(match[3])
  if (month < 1 || month > 12 || day < 1 || day > 31) return undefined

  const date = new Date(year, month - 1, day)
  if (date.getFullYear() !== year || date.getMonth() !== month - 1 || date.getDate() !== day) {
    return undefined
  }
  return date
}

/** Writes typed or pasted text as `dd/mm/yyyy`. Deleting never adds a slash back. */
export function typedDateText(next: string, previous: string): string {
  const parts: string[] = []
  let current = ''
  for (const char of next) {
    if (/\d/.test(char)) {
      if (current.length === PART_LENGTHS[parts.length]) {
        if (parts.length === PART_LENGTHS.length - 1) continue
        parts.push(current)
        current = ''
      }
      current += char
    } else if (/[./-]/.test(char) && current !== '' && parts.length < PART_LENGTHS.length - 1) {
      parts.push(current)
      current = ''
    }
  }

  const text = [...parts, current].join('/')
  const isDeleting = next.length < previous.length
  const closesPart =
    current.length === PART_LENGTHS[parts.length] && parts.length < PART_LENGTHS.length - 1
  return !isDeleting && closesPart ? `${text}/` : text
}

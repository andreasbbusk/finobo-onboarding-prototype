import type { ChangeEvent, ClipboardEvent } from 'react'

/** A whole number's text with its thousands regrouped, or null when it is not one. */
function regroup(text: string, locale: string) {
  const numberFormat = new Intl.NumberFormat(locale)
  const group = numberFormat.formatToParts(1000).find((part) => part.type === 'group')
  if (!group) return null
  // iOS smart insert puts a space before pasted text (1.000 25), so whitespace goes too.
  const raw = text.split(group.value).join('').replace(/\s/g, '')
  // Past 15 digits `Number` rounds, so longer text stays as typed.
  if (!/^-?\d{1,15}$/.test(raw)) return null
  return { formatted: numberFormat.format(Number(raw)), group: group.value }
}

/**
 * Base UI keeps typed text raw until blur, so a whole number is regrouped here (1000000 →
 * 1.000.000) before Base UI reads it. The caret keeps its place among the digits.
 */
function groupWhileTyping(input: HTMLInputElement, locale: string, deletingForward: boolean) {
  const regrouped = regroup(input.value, locale)
  if (!regrouped || regrouped.formatted === input.value) return
  const { formatted, group } = regrouped
  const digitsBeforeCaret = input.value
    .slice(0, input.selectionStart ?? 0)
    .replace(/\D/g, '').length
  let caret = 0
  for (let seen = 0; caret < formatted.length && seen < digitsBeforeCaret; caret++) {
    if (/\d/.test(formatted[caret] ?? '')) seen++
  }
  // Delete just removed the separator that regrouping puts back; step over it so the next one moves on.
  if (deletingForward && formatted.startsWith(group, caret)) caret += group.length
  input.value = formatted
  input.setSelectionRange(caret, caret)
}

/** Regroups a whole number as it is typed. */
export function groupOnChange(event: ChangeEvent<HTMLInputElement>, locale: string) {
  const { nativeEvent } = event
  const deletingForward =
    nativeEvent instanceof InputEvent && nativeEvent.inputType === 'deleteContentForward'
  groupWhileTyping(event.currentTarget, locale, deletingForward)
}

/** The input's text once `pasted` replaces its selection. */
export function textAfterPaste(input: HTMLInputElement, pasted: string) {
  return (
    input.value.slice(0, input.selectionStart ?? 0) +
    pasted +
    input.value.slice(input.selectionEnd ?? input.value.length)
  )
}

/**
 * Base UI writes a paste without a change event, so it would stay ungrouped. A paste of plain
 * digits goes through the input event instead, which `groupOnChange` and Base UI both read.
 * Without `maxLength` that is the browser's own paste, which keeps the undo history. With one it
 * is written here: a native paste is cut to `maxLength`, separators and spaces included, which
 * can drop digits. A paste whose regrouped text exceeds `maxLength` is dropped whole.
 */
export function groupOnPaste(
  event: ClipboardEvent<HTMLInputElement> & { preventBaseUIHandler: () => void },
  locale: string,
) {
  const input = event.currentTarget
  const pasted = event.clipboardData.getData('text/plain')
  const next = textAfterPaste(input, pasted)
  const regrouped = regroup(next, locale)
  if (!regrouped) return
  event.preventBaseUIHandler()
  if (input.maxLength < 0) return
  event.preventDefault()
  // The field shows the regrouped text, so that is what the cap applies to; a paste past it is dropped.
  if (regrouped.formatted.length > input.maxLength) return
  const caret = (input.selectionStart ?? 0) + pasted.length
  // The prototype setter, so React sees the new value as a change.
  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')?.set?.call(input, next)
  input.setSelectionRange(caret, caret)
  input.dispatchEvent(new Event('input', { bubbles: true }))
}

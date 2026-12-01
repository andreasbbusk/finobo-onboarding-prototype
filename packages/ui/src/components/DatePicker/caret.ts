/** Call from `onChange` when the field rewrites its text, so the caret stays before the same trailing digits. */
export function keepCaret(input: HTMLInputElement) {
  const { value, selectionStart } = input
  if (selectionStart == null || selectionStart >= value.length) return
  const after = countDigits(value.slice(selectionStart))

  queueMicrotask(() => {
    const position = caretAfter(input.value, countDigits(input.value) - after)
    input.setSelectionRange(position, position)
  })
}

function countDigits(text: string): number {
  return text.replace(/\D/g, '').length
}

function caretAfter(text: string, digits: number): number {
  if (digits <= 0) return 0
  let seen = 0
  for (let index = 0; index < text.length; index++) {
    if (/\d/.test(text[index] as string)) seen++
    if (seen === digits) return index + 1
  }
  return text.length
}

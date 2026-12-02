/**
 * Continue does not stay shut on a gap: it marks the fields and sends the keyboard to the first one.
 * Waits a frame, so the errors from the same press are on the page. A radio group is not focusable
 * itself, so its checked or first option is.
 */
export function focusFirstInvalid() {
  requestAnimationFrame(() => {
    const invalid = document.querySelector<HTMLElement>('[aria-invalid="true"]')
    const target = invalid?.matches('input, textarea, button, [role="checkbox"]')
      ? invalid
      : invalid?.querySelector<HTMLElement>(
          '[role="radio"][aria-checked="true"], [role="radio"], input',
        )
    target?.focus()
  })
}

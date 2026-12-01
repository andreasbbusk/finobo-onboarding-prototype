/** Read the destination from a thrown TanStack `redirect()`. */
export function getRedirectTo(error: unknown): string | undefined {
  if (typeof error !== 'object' || error === null) return undefined

  if ('to' in error && typeof error.to === 'string') return error.to

  const options = 'options' in error ? error.options : undefined
  if (typeof options === 'object' && options !== null && 'to' in options) {
    const to = options.to
    if (typeof to === 'string') return to
  }

  return undefined
}

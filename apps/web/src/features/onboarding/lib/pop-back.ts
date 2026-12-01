import type { AnyRouter } from '@tanstack/react-router'

/**
 * Pops the entry a forward move pushed, so browser back never returns to the view just left.
 * With nothing to pop, such as after a deep link, it runs `replace` instead.
 */
export function popBack(router: AnyRouter, canGoBack: boolean, replace: () => Promise<unknown>) {
  if (!canGoBack) return replace()
  return new Promise<void>((resolve) => {
    const stop = router.subscribe('onResolved', () => {
      stop()
      resolve()
    })
    router.history.back()
  })
}

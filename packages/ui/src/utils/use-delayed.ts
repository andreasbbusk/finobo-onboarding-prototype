import { useEffect, useState } from 'react'

/** How long a pending state waits before it shows, so every control agrees on when a request is slow. */
export const PENDING_DELAY_MS = 200

/** How long a pending state stays once shown, so a call landing just past the delay doesn't flash it. */
export const PENDING_MIN_SHOWN_MS = 400

/** True once `active` has held for `ms`, so a fast load never flashes its loading state. */
export function useDelayed(active: boolean, ms: number) {
  const [elapsed, setElapsed] = useState(false)
  useEffect(() => {
    if (!active) return
    const timer = setTimeout(() => setElapsed(true), ms)
    return () => {
      clearTimeout(timer)
      setElapsed(false)
    }
  }, [active, ms])
  return active && elapsed
}

/** True while `on` is, and for at least `ms` after each time it turns on. */
export function useHeld(on: boolean, ms: number) {
  const [wasOn, setWasOn] = useState(false)
  const [run, setRun] = useState(0)
  const [heldRun, setHeldRun] = useState(0)
  // Count rising edges during render, so turning off never cancels the running hold.
  if (on !== wasOn) {
    setWasOn(on)
    if (on) setRun(run + 1)
  }
  useEffect(() => {
    if (run === 0) return
    const timer = setTimeout(() => setHeldRun(run), ms)
    return () => clearTimeout(timer)
  }, [run, ms])
  return on || heldRun !== run
}

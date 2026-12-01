import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { useDelayed, useHeld } from '../use-delayed'

const MS = 200

function advance(ms: number) {
  act(() => {
    vi.advanceTimersByTime(ms)
  })
}

describe('useDelayed', () => {
  beforeEach(() => vi.useFakeTimers())
  afterEach(() => vi.useRealTimers())

  it('turns true only once active has held for the delay', () => {
    const { result } = renderHook(() => useDelayed(true, MS))

    expect(result.current).toBe(false)
    advance(MS - 1)
    expect(result.current).toBe(false)
    advance(1)
    expect(result.current).toBe(true)
  })

  it('stays false when it was never active', () => {
    const { result } = renderHook(() => useDelayed(false, MS))

    advance(MS * 5)
    expect(result.current).toBe(false)
  })

  it('never shows when the work finishes inside the delay', () => {
    const { result, rerender } = renderHook(({ active }) => useDelayed(active, MS), {
      initialProps: { active: true },
    })

    advance(MS - 50)
    rerender({ active: false })
    advance(MS * 5)
    expect(result.current).toBe(false)
  })

  it('turns false the moment active ends, with no delay on the way out', () => {
    const { result, rerender } = renderHook(({ active }) => useDelayed(active, MS), {
      initialProps: { active: true },
    })

    advance(MS)
    expect(result.current).toBe(true)
    rerender({ active: false })
    expect(result.current).toBe(false)
  })

  it('never renders true on the frame where active ends', () => {
    const rendered: boolean[] = []
    const { rerender } = renderHook(
      ({ active }) => {
        const shown = useDelayed(active, MS)
        rendered.push(shown)
        return shown
      },
      { initialProps: { active: true } },
    )

    advance(MS)
    rendered.length = 0
    rerender({ active: false })
    expect(rendered).not.toContain(true)
  })

  it('does not let a cancelled run speed up the next one', () => {
    const { result, rerender } = renderHook(({ active }) => useDelayed(active, MS), {
      initialProps: { active: true },
    })

    advance(MS - 50)
    rerender({ active: false })
    rerender({ active: true })
    advance(60)
    expect(result.current).toBe(false)
    advance(MS - 60)
    expect(result.current).toBe(true)
  })

  it('makes a second run wait the full delay again', () => {
    const { result, rerender } = renderHook(({ active }) => useDelayed(active, MS), {
      initialProps: { active: true },
    })

    advance(MS)
    rerender({ active: false })
    rerender({ active: true })
    expect(result.current).toBe(false)
    advance(MS - 1)
    expect(result.current).toBe(false)
    advance(1)
    expect(result.current).toBe(true)
  })
})

describe('useHeld', () => {
  beforeEach(() => vi.useFakeTimers())
  afterEach(() => vi.useRealTimers())

  it('stays false when it was never on', () => {
    const { result } = renderHook(() => useHeld(false, MS))
    expect(result.current).toBe(false)
  })

  it('stays on for the full hold when on ends early', () => {
    const { result, rerender } = renderHook(({ on }) => useHeld(on, MS), {
      initialProps: { on: true },
    })

    advance(50)
    rerender({ on: false })
    expect(result.current).toBe(true)
    advance(MS - 51)
    expect(result.current).toBe(true)
    advance(1)
    expect(result.current).toBe(false)
  })

  it('turns off at once when on outlasts the hold', () => {
    const { result, rerender } = renderHook(({ on }) => useHeld(on, MS), {
      initialProps: { on: true },
    })

    advance(MS * 2)
    rerender({ on: false })
    expect(result.current).toBe(false)
  })

  it('stays on without a gap when on returns during the hold', () => {
    const { result, rerender } = renderHook(({ on }) => useHeld(on, MS), {
      initialProps: { on: true },
    })

    advance(50)
    rerender({ on: false })
    rerender({ on: true })
    advance(MS)
    expect(result.current).toBe(true)
    rerender({ on: false })
    expect(result.current).toBe(false)
  })
})

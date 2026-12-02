import { settle, softExit } from '@finobo/ui'
import { animate } from 'motion/react'

/** Plain animate() calls ignore the MotionConfig at the root, so each checks this itself. */
export function prefersReducedMotion() {
  return window.matchMedia('(prefers-reduced-motion: reduce)').matches
}

/**
 * The one out/in used wherever a swap commits between two states: fade what leaves, commit, then
 * `fadeBack`. Parts that outlive the swap light up again; new ones fade themselves in.
 */
export function fadeOut(parts: Element[], extra: Record<string, number> = {}) {
  return Promise.all(parts.map((part) => animate(part, { opacity: 0, ...extra }, softExit)))
}

export function fadeBack(parts: Element[]) {
  for (const part of parts) if (part.isConnected) void animate(part, { opacity: 1, y: 0 }, softExit)
}

/**
 * Where parts stand now, for `glideFrom` after the commit. The motion library's own layout animation
 * cannot do this here: the layout flips over two commits, and it would glide from the first.
 */
export function placesOf(parts: Element[]) {
  return parts.map((part) => [part, part.getBoundingClientRect()] as const)
}

/**
 * After a commit moved them, parts glide from where they stood to where they are. One spring drives
 * them all, so they start in the same frame, keep the same pace and arrive together; each part's path is
 * a straight line. The offset is set before the first paint, or the new place would show for one frame.
 */
export function glideFrom(places: ReturnType<typeof placesOf>) {
  if (prefersReducedMotion()) return
  const raw = places.map(([part, before]) => {
    const now = part.getBoundingClientRect()
    return { part: part as HTMLElement, x: before.left - now.left, y: before.top - now.top }
  })
  // A part inside another that moves is carried by it, so it only makes up the difference.
  const moves = raw
    .map((move) => {
      const carriers = raw.filter((other) => other !== move && other.part.contains(move.part))
      return {
        part: move.part,
        x: carriers.reduce((x, carrier) => x - carrier.x, move.x),
        y: carriers.reduce((y, carrier) => y - carrier.y, move.y),
      }
    })
    .filter(({ x, y }) => Math.abs(x) > 1 || Math.abs(y) > 1)
  glideBy(moves)
}

/** Starts every part offset by its own amount and brings them all home on one spring. */
function glideBy(moves: { part: HTMLElement; x: number; y: number }[]) {
  if (moves.length === 0) return
  const place = (left: number) => {
    for (const { part, x, y } of moves) part.style.translate = `${x * left}px ${y * left}px`
  }
  place(1)
  void animate(1, 0, { ...settle, onUpdate: place }).then(() => {
    for (const { part } of moves) part.style.translate = ''
  })
}

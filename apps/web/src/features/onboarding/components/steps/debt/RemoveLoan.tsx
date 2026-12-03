import { Button, swapInPlace } from '@finobo/ui'
import { AnimatePresence, motion } from 'motion/react'
import { useEffect, useId, useRef, useState } from 'react'

import { useIsDesktop } from '~/hooks/use-is-desktop'
import * as m from '~/paraglide/messages.js'

import { useGlideHeight } from '../../../hooks/use-glide-height'

/** Sits under save, out of the way of a thumb looking to close the card, and asks before it deletes. */
export function RemoveLoan({ number, onRemove }: { number: number; onRemove: () => void }) {
  const [asking, setAsking] = useState(false)
  const questionId = useId()
  const question = useRef<HTMLParagraphElement>(null)
  const removeButton = useRef<HTMLButtonElement>(null)
  // Set once the question is backed out of, so focus returns to remove then and never on opening the card.
  const backedOut = useRef(false)
  const desktop = useIsDesktop()
  const frame = useGlideHeight<HTMLDivElement>(desktop ? (asking ? 'ask' : 'link') : null)

  useEffect(() => {
    if (asking) question.current?.focus({ preventScroll: true })
    else if (backedOut.current) removeButton.current?.focus({ preventScroll: true })
  }, [asking])

  function keep() {
    backedOut.current = true
    setAsking(false)
  }

  // The frame glides between the two heights while the states cross-fade, so the card under them
  // moves once and evenly. The 4px bleed leaves room for the focus rings the glide's overflow clips.
  return (
    <div ref={frame} className="relative -m-1">
      <AnimatePresence mode="popLayout" initial={false}>
        <motion.div
          key={asking ? 'ask' : 'link'}
          initial="hidden"
          animate="visible"
          exit="exit"
          variants={swapInPlace}
        >
          <div className="p-1">
            {asking ? (
              <div
                role="group"
                aria-labelledby={questionId}
                className="flex flex-col gap-3"
                onKeyDown={(event) => {
                  if (event.key !== 'Escape') return
                  event.stopPropagation()
                  keep()
                }}
              >
                <p
                  id={questionId}
                  ref={question}
                  tabIndex={-1}
                  className="text-body text-foreground text-pretty font-medium outline-none"
                >
                  {m.onboarding_debt_remove_confirm({ number })}
                </p>
                <div className="flex flex-wrap gap-3">
                  <Button variant="destructive" className="flex-1" onClick={onRemove}>
                    {m.onboarding_debt_remove_yes()}
                  </Button>
                  <Button variant="outline" className="flex-1" onClick={keep}>
                    {m.onboarding_debt_remove_keep()}
                  </Button>
                </div>
              </div>
            ) : (
              <Button
                ref={removeButton}
                variant="link"
                className="mx-auto flex"
                aria-label={m.onboarding_debt_remove_label({ number })}
                onClick={() => setAsking(true)}
              >
                {m.onboarding_debt_remove()}
              </Button>
            )}
          </div>
        </motion.div>
      </AnimatePresence>
    </div>
  )
}

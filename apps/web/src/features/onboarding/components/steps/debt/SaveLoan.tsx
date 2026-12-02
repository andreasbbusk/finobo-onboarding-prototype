import { Button, Collapse } from '@finobo/ui'
import { Check } from 'lucide-react'
import { useLayoutEffect, useRef, useState } from 'react'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { type LoanField } from '../../../lib/loans'
import { fieldName } from './loan-copy'
import { goToField } from './loan-focus'

export function SaveLoan({
  missing,
  onSave,
}: {
  missing: readonly LoanField[]
  onSave: () => void
}) {
  const title = useRef<HTMLParagraphElement>(null)
  const [taps, setTaps] = useState(0)
  useLayoutEffect(() => {
    if (taps === 0) return
    // Read out on every tap, the second one included.
    title.current?.focus({ preventScroll: true })
  }, [taps])

  return (
    // The rule ends the fields and starts the action, so save reads as the card's own and not as one more choice.
    <div className="border-border/30 flex flex-col border-t pt-5 lg:col-span-2">
      <Button
        type="button"
        variant="outline"
        size="lg"
        className="w-full lg:w-auto lg:min-w-60 lg:self-end"
        onClick={() => {
          setTaps((count) => count + 1)
          onSave()
        }}
      >
        <Check size={18} strokeWidth={2} aria-hidden />
        {m.onboarding_debt_save()}
      </Button>
      {/* Under the button: above it, the message would push save down under the thumb that just tapped it. */}
      {/* The gap sits inside, so it grows with the message instead of jumping in ahead of it. */}
      <Collapse show={missing.length > 0}>
        <p
          ref={title}
          tabIndex={-1}
          className="text-small text-destructive text-pretty pt-3 font-semibold outline-none"
        >
          {m.onboarding_debt_missing_title()} <MissingNames missing={missing} />.
        </p>
      </Collapse>
    </div>
  )
}

/** Each name jumps to its field. The comma stays with the name, because Safari breaks after the button. */
function MissingNames({ missing }: { missing: readonly LoanField[] }) {
  const locale = getLocale()
  const items = missing.map((field) => ({
    field,
    name: fieldName(field).toLocaleLowerCase(locale),
  }))
  const parts = new Intl.ListFormat(locale, { type: 'conjunction', style: 'long' }).formatToParts(
    items.map((item) => item.name),
  )
  let next = 0

  return parts.map((part, index) => {
    if (part.type !== 'element') {
      const commaTaken = parts[index - 1]?.type === 'element' && part.value.startsWith(',')
      return commaTaken ? part.value.slice(1) : part.value
    }
    const item = items[next]
    next += 1
    if (!item) return null
    const comma = parts[index + 1]?.value.startsWith(',') ? ',' : ''
    return (
      <span key={item.field} className="whitespace-nowrap">
        <button
          type="button"
          onClick={() => goToField(item.field)}
          className="focus-visible:ring-ring cursor-pointer underline decoration-current/40 underline-offset-2 hover:decoration-current focus-visible:ring-2 focus-visible:outline-none"
        >
          {item.name}
        </button>
        {comma}
      </span>
    )
  })
}

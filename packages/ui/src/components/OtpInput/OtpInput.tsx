import { OTPField } from '@base-ui/react/otp-field'
import { useEffect, useLayoutEffect, useRef, type RefObject } from 'react'

import { cn } from '../../utils/cn'
import { PENDING_DELAY_MS, useDelayed } from '../../utils/use-delayed'
import { ErrorText, FormField } from '../FormField/FormField'
import { Label } from '../Label/Label'

const SUCCESS_FADE_MS = 300

// The 1rem floor stops iOS Safari zooming in when a box takes focus.
const boxClassName = cn(
  'border-input bg-card text-foreground aspect-7/8 w-full border text-center font-bold tabular-nums',
  'text-[length:clamp(1rem,100cqi*3/7,theme(--text-h3))] leading-none rounded-[min(100cqi*2/7,theme(--radius-2xl))]',
  'focus-visible:ring-ring outline-none transition-[border-color,background-color,box-shadow] duration-150 ease-out',
  'focus-visible:ring-2 focus-visible:ring-offset-2',
  'disabled:cursor-not-allowed disabled:opacity-50',
  'aria-invalid:border-destructive aria-invalid:focus-visible:ring-destructive',
)

const acceptedBoxClassName = 'border-success bg-success/5 selection:bg-transparent'

// Under reduced motion the boxes hold the wave's low point instead. The focused box's
// selected digit follows the pulse too, instead of keeping the selection's colours.
const checkingBoxClassName = cn(
  'motion-safe:animate-otp-checking selection:bg-transparent selection:text-inherit',
  'motion-reduce:text-foreground/65 motion-reduce:bg-[color-mix(in_oklab,var(--color-foreground)_8%,var(--color-card))]',
)

// A quarter of the 700ms dip in the otp-checking keyframes, so neighbouring boxes overlap and the
// low point rolls across the code like a wave.
const CHECKING_STAGGER_MS = 175

// A container per box, so text and radius scale with the box's own width.
const boxFrameClassName = '@container max-w-14 min-w-0 flex-1 sm:max-w-16'

export type OtpInputVerdict =
  { readonly kind: 'rejected'; readonly message: string } | { readonly kind: 'accepted' }

export interface OtpInputProps {
  label: string
  length: number
  value: string
  onChange: (value: string) => void
  onComplete?: (value: string) => void
  verdict?: OtpInputVerdict
  disabled?: boolean
  /** The code is being checked: the boxes pulse once it takes longer than 200 ms. `pendingLabel` is read out. */
  pending?: boolean
  pendingLabel?: string
  autoFocus?: boolean
  /** From lg the label sits left and the boxes fill the width, as in a form, instead of a centred row of squares. */
  fill?: boolean
}

// A clear the field reported keeps the caret, so Backspace does not close the iPhone keyboard.
// A clear that arrives from outside blurs, so the next tap can open it.
function useReleaseFocusWhenCleared(value: string, boxes: RefObject<(HTMLInputElement | null)[]>) {
  const previousValue = useRef(value)
  const lastReported = useRef<string | null>(null)

  useEffect(() => {
    const wasCleared = value === '' && previousValue.current !== ''
    const fromField = lastReported.current === value
    if (!fromField) lastReported.current = null
    previousValue.current = value
    if (!wasCleared || fromField) return
    const active = document.activeElement
    if (!(active instanceof HTMLElement)) return
    if (boxes.current.some((box) => box === active)) active.blur()
  }, [value, boxes])

  return (next: string) => {
    lastReported.current = next
  }
}

function reportOtpChange(
  previous: string,
  next: string,
  length: number,
  reason: string,
  onChange: (value: string) => void,
  onComplete?: (value: string) => void,
) {
  onChange(next)
  if (reason !== 'input-change' || previous.length !== length || next.length !== length) return
  if (next === previous) return
  onComplete?.(next)
}

function useDropHiddenInputConstraints(group: RefObject<HTMLDivElement | null>) {
  useLayoutEffect(() => {
    const hidden = group.current?.parentElement?.querySelector('input[aria-hidden="true"]')
    if (!(hidden instanceof HTMLInputElement)) return
    hidden.removeAttribute('minlength')
    hidden.removeAttribute('pattern')
    hidden.required = false
  })
}

interface OtpBoxProps {
  index: number
  label: string
  autoFocus: boolean
  isAccepted: boolean
  isChecking: boolean
  fill: boolean
  inputRef: (box: HTMLInputElement | null) => void
}

function OtpBox({ index, label, autoFocus, isAccepted, isChecking, fill, inputRef }: OtpBoxProps) {
  // One label would give every box the same name, so later boxes repeat it with their position.
  const accessibleName = index === 0 ? undefined : `${label} ${index + 1}`

  return (
    <span className={cn(boxFrameClassName, fill && 'lg:max-w-none')}>
      <OTPField.Input
        ref={inputRef}
        autoFocus={autoFocus}
        aria-label={accessibleName}
        className={cn(
          boxClassName,
          isAccepted && acceptedBoxClassName,
          isChecking && checkingBoxClassName,
          fill && 'lg:aspect-auto lg:h-14 lg:rounded-2xl',
        )}
        style={{
          transitionDuration: isAccepted ? `${SUCCESS_FADE_MS}ms` : undefined,
          animationDelay: isChecking ? `${index * CHECKING_STAGGER_MS}ms` : undefined,
        }}
      />
    </span>
  )
}

export function OtpInput({
  label,
  length,
  value,
  onChange,
  onComplete,
  verdict,
  disabled,
  pending,
  pendingLabel,
  autoFocus,
  fill = false,
}: OtpInputProps) {
  const checking = useDelayed(pending === true, PENDING_DELAY_MS)
  const boxes = useRef<(HTMLInputElement | null)[]>([])
  const groupRef = useRef<HTMLDivElement>(null)
  const reportFieldValue = useReleaseFocusWhenCleared(value, boxes)
  useDropHiddenInputConstraints(groupRef)

  return (
    <FormField invalid={verdict?.kind === 'rejected'} disabled={disabled}>
      <Label className={cn('text-center', fill && 'lg:text-left')}>{label}</Label>
      <OTPField.Root
        ref={groupRef}
        length={length}
        value={value}
        onValueChange={(next, details) => {
          reportFieldValue(next)
          reportOtpChange(value, next, length, details.reason, onChange, onComplete)
        }}
        onValueComplete={onComplete}
        className="flex justify-center gap-3 sm:gap-4 motion-safe:data-invalid:animate-otp-reject"
      >
        {Array.from({ length }, (_, index) => (
          <OtpBox
            key={index}
            index={index}
            label={label}
            autoFocus={autoFocus === true && index === 0}
            isAccepted={verdict?.kind === 'accepted'}
            isChecking={checking}
            fill={fill}
            inputRef={(box) => {
              boxes.current[index] = box
            }}
          />
        ))}
      </OTPField.Root>
      <ErrorText className={cn('text-center', fill && 'lg:text-left')}>
        {verdict?.kind === 'rejected' ? verdict.message : null}
      </ErrorText>
      <span role="status" className="sr-only">
        {checking ? pendingLabel : ''}
      </span>
    </FormField>
  )
}

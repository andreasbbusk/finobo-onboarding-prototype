import { Button, OtpInput, type OtpInputVerdict } from '@finobo/ui'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { type CSSProperties, useEffect, useReducer, useRef, useState } from 'react'

import * as m from '~/paraglide/messages.js'

import { expiresAt, formatPhone, isCodeExpired, SMS_CODE_LENGTH } from '../../../lib/contact'
import { onboardingErrorMessage } from '../../../lib/errors'
import { trackOtpFailed, trackOtpResent } from '../../../lib/tracking'
import { sendCode } from '../../../onboarding.queries'
import { useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingAdvisor } from '../../shell/onboarding-shell-context'
import { canRetry, renewProof, verifyCode } from './contact-view'

type CodeViewMode =
  | { kind: 'contact'; onChangePhone: () => void }
  /** Renews the proof outside the flow: no lead, no calculation, no advisor. */
  | { kind: 'renew' }

/** `phone` is the E.164 number the code went to. */
export function CodeView({
  phone,
  mode,
  onVerified,
}: {
  phone: string
  mode: CodeViewMode
  /** Runs once the accepted state has shown. */
  onVerified: () => void
}) {
  const expired = useCodeExpired()
  const setPhoneProof = useOnboardingStore((state) => state.setPhoneProof)
  const [code, setCode] = useState('')
  const [retrying, setRetrying] = useState(false)
  const verify = useVerify(phone, mode.kind === 'renew')
  // The caller sent the first code before this view mounted. Counts per mount; a new number remounts it.
  const sends = useRef(1)
  const resend = useMutation({
    mutationFn: sendCode,
    onSuccess: ({ expiresInSeconds }) => {
      sends.current += 1
      trackOtpResent(sends.current, mode.kind)
      setPhoneProof({ status: 'sent', phone, expiresAt: expiresAt(expiresInSeconds) })
      setCode('')
      verify.reset()
    },
  })
  const verdict = verify.isSuccess ? ACCEPTED : codeVerdict(expired, verify.error)
  // Verify and resend must not overlap: a late resend resets the proof to `sent`, two verifies record the lead twice.
  const canVerify = !expired && !verify.isPending && !verify.isSuccess && !resend.isPending
  const submit = (value: string) => {
    if (value.length === SMS_CODE_LENGTH && canVerify) verify.mutate(value)
  }
  // Stays mounted and enabled while its own retry runs, so keyboard focus stays on it: unmounting or disabling it
  // drops focus to <body>. A second press is a no-op through `canVerify`; the boxes show the check.
  const showRetry = verify.isPending
    ? retrying
    : verify.isError && canVerify && canRetry(verify.error)

  // An inline callback changes on every parent render, which would restart the delay, so the timer reads the latest one.
  const latestOnVerified = useRef(onVerified)
  useEffect(() => {
    latestOnVerified.current = onVerified
  })
  // The accepted state shows first, so the jump to the next step does not feel unreal. Leaving the view cancels it.
  useEffect(() => {
    if (!verify.isSuccess) return
    const timer = setTimeout(() => latestOnVerified.current(), CONFIRMATION_MS)
    return () => clearTimeout(timer)
  }, [verify.isSuccess])

  return (
    <div className="flex flex-1 flex-col">
      {mode.kind === 'contact' && <ContactCodeAdvisor phone={phone} />}
      {/* shortcut: mirrors OtpInput's box caps (3.5rem, sm 4rem) and gaps (0.75rem, sm 1rem), so the links end where the boxes do; move into OtpInput if a second caller needs it. */}
      <div
        className={`flex w-full max-w-[calc(var(--boxes)*3.5rem+(var(--boxes)-1)*0.75rem)] flex-col gap-3 sm:max-w-[calc(var(--boxes)*4rem+(var(--boxes)-1)*1rem)] ${mode.kind === 'contact' ? 'mx-auto lg:max-w-none' : ''}`}
        style={{ '--boxes': SMS_CODE_LENGTH } as CSSProperties}
      >
        <OtpInput
          label={m.onboarding_contact_code_label()}
          length={SMS_CODE_LENGTH}
          value={code}
          onChange={(next) => {
            // Locked while the code is checked; not disabled, so the keyboard stays open for a retype.
            if (verify.isPending || verify.isSuccess) return
            setCode(next)
            setRetrying(false)
            verify.reset()
          }}
          onComplete={submit}
          verdict={verdict}
          pending={verify.isPending}
          pendingLabel={
            verify.calculating
              ? m.onboarding_contact_code_calculating()
              : m.onboarding_contact_code_checking()
          }
          autoFocus
          fill={mode.kind === 'contact'}
        />
        <CodeLinks
          busy={resend.isPending || verify.isPending || verify.isSuccess}
          onResend={() => resend.mutate(phone)}
          onChangePhone={mode.kind === 'contact' ? mode.onChangePhone : undefined}
        />
        <p role="status" className="text-small text-muted-foreground">
          {codeStatus(verify, resend)}
        </p>
        {showRetry && (
          <Button
            variant="link"
            className="self-start"
            onClick={() => {
              setRetrying(true)
              submit(code)
            }}
          >
            {m.error_retry()}
          </Button>
        )}
      </div>
    </div>
  )
}

/** Re-renders when the code runs out, so the expired message shows without waiting for a keypress. */
function useCodeExpired() {
  const proof = useOnboardingStore((state) => state.phoneProof)
  const [, rerender] = useReducer((tick: number) => tick + 1, 0)
  const sentUntil = proof.status === 'sent' ? proof.expiresAt : null
  useEffect(() => {
    if (sentUntil === null) return
    const timer = setTimeout(rerender, Math.max(0, sentUntil - Date.now()))
    return () => clearTimeout(timer)
  }, [sentUntil])
  return isCodeExpired(proof)
}

/** The flow's voice for the code step; a renewal outside the flow has none. */
function ContactCodeAdvisor({ phone }: { phone: string }) {
  useOnboardingAdvisor(
    m.onboarding_advisor_contact_code({ length: SMS_CODE_LENGTH, phone: formatPhone(phone) }),
    'contact-code',
    { masked: true },
  )
  return null
}

function useVerify(phone: string, renewOnly: boolean) {
  const queryClient = useQueryClient()
  const [calculating, setCalculating] = useState(false)
  const mutation = useMutation({
    mutationFn: (code: string) =>
      renewOnly ? renewProof(code, phone) : verifyCode(code, phone, queryClient, setCalculating),
    // A wrapper, so the mutation keeps inferring `Error` rather than the tracker's `unknown`.
    onError: (error) => trackOtpFailed(error, renewOnly ? 'renew' : 'contact'),
  })
  return { ...mutation, calculating }
}

/** How long the accepted state shows before the next step opens. */
const CONFIRMATION_MS = 500

const ACCEPTED: OtpInputVerdict = { kind: 'accepted' }

function codeVerdict(expired: boolean, error: Error | null): OtpInputVerdict | undefined {
  if (expired) return { kind: 'rejected', message: m.onboarding_contact_code_expired() }
  return error ? { kind: 'rejected', message: onboardingErrorMessage(error) } : undefined
}

/** One status line, read out by screen readers: the accepted code, or the resend's outcome. */
function codeStatus(
  verify: { isSuccess: boolean },
  resend: { isSuccess: boolean; error: Error | null },
) {
  if (verify.isSuccess) return m.onboarding_contact_code_accepted()
  if (resend.error) return onboardingErrorMessage(resend.error)
  return resend.isSuccess ? m.onboarding_contact_resent() : ''
}

function CodeLinks({
  busy,
  onResend,
  onChangePhone,
}: {
  busy: boolean
  onResend: () => void
  onChangePhone: (() => void) | undefined
}) {
  return (
    <div className="flex items-center justify-between gap-3">
      <Button variant="link" disabled={busy} onClick={onResend}>
        {m.onboarding_contact_resend()}
      </Button>
      {onChangePhone && (
        <Button variant="link" disabled={busy} onClick={onChangePhone}>
          {m.onboarding_contact_change_phone()}
        </Button>
      )}
    </div>
  )
}

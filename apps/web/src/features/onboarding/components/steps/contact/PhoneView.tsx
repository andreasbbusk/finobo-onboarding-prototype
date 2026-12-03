import { normalizeDanishPhone } from '@finobo/api-contracts/shared'
import { Button, ErrorText, FormField, HelperText, Input, Label } from '@finobo/ui'
import { useMutation } from '@tanstack/react-query'
import { type FormEvent, useState } from 'react'

import * as m from '~/paraglide/messages.js'

import {
  expiresAt,
  isCodeExpired,
  isCodePending,
  isPhoneValid,
  isPhoneVerified,
  localPhoneDigits,
  SMS_CODE_LENGTH,
} from '../../../lib/contact'
import { onboardingErrorMessage } from '../../../lib/errors'
import { focusFirstInvalid } from '../../../lib/focus-invalid'
import { trackOtpSent } from '../../../lib/tracking'
import { sendCode } from '../../../onboarding.queries'
import { useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingAdvisor } from '../../shell/onboarding-shell-context'
import { StepFooter } from '../../shell/StepFooter'

export function PhoneView({ onBack, onSent }: { onBack: () => void; onSent: () => void }) {
  const phone = useOnboardingStore((state) => state.contact.phone)
  const codeLive = useOnboardingStore(
    (state) =>
      isPhoneVerified(state.contact, state.phoneProof) ||
      (isCodePending(state.contact, state.phoneProof) && !isCodeExpired(state.phoneProof)),
  )
  useOnboardingAdvisor(m.onboarding_advisor_contact_phone(), 'contact-phone')
  const patchContact = useOnboardingStore((state) => state.patchContact)
  const setPhoneProof = useOnboardingStore((state) => state.setPhoneProof)
  // Recorded in the hook, not per call: the SMS is sent even if the view was left.
  const send = useMutation({
    mutationFn: sendCode,
    onSuccess: ({ expiresInSeconds }, e164) => {
      setPhoneProof({ status: 'sent', phone: e164, expiresAt: expiresAt(expiresInSeconds) })
      trackOtpSent()
    },
  })
  const [tried, setTried] = useState(false)
  const error = phoneError(tried && !isPhoneValid(phone), send.error)

  function submit(event: FormEvent) {
    event.preventDefault()
    setTried(true)
    if (!isPhoneValid(phone)) return focusFirstInvalid()
    // A live code or proof for this number is still valid, so a second SMS would only cost money.
    if (codeLive) return onSent()
    const e164 = normalizeDanishPhone(phone)
    send.mutate(e164, { onSuccess: onSent })
  }

  return (
    <form
      id="contact-phone-form"
      noValidate
      onSubmit={submit}
      className="flex flex-1 flex-col gap-6"
    >
      <PhoneField
        value={phone}
        error={error}
        onChange={(value) => {
          send.reset()
          patchContact({ phone: localPhoneDigits(value) })
        }}
      />
      <StepFooter onBack={onBack}>
        <Button
          type="submit"
          form="contact-phone-form"
          size="lg"
          className="w-full"
          pending={send.isPending}
          pendingLabel={m.onboarding_contact_sending()}
        >
          {m.onboarding_continue()}
        </Button>
      </StepFooter>
    </form>
  )
}

function phoneError(invalid: boolean, sendError: Error | null) {
  if (invalid) return m.onboarding_contact_phone_invalid()
  return sendError ? onboardingErrorMessage(sendError) : undefined
}

function PhoneField({
  value,
  error,
  onChange,
}: {
  value: string
  error: string | undefined
  onChange: (value: string) => void
}) {
  return (
    <FormField invalid={error !== undefined} className="bg-card rounded-2xl p-6">
      <Label className="font-medium">
        {m.onboarding_contact_phone_label()}
        <span className="sr-only"> (+45)</span>
      </Label>
      <div className="flex">
        <span
          aria-hidden="true"
          className="border-input bg-muted text-body text-foreground h-touch flex shrink-0 items-center rounded-l-2xl border border-r-0 px-3 tabular-nums select-none"
        >
          +45
        </span>
        <Input
          type="tel"
          inputMode="tel"
          autoComplete="tel-national"
          placeholder={m.onboarding_contact_phone_placeholder()}
          className="min-w-0 flex-1 rounded-l-none tabular-nums"
          value={value}
          onChange={(event) => onChange(event.target.value)}
        />
      </div>
      <ErrorText>{error}</ErrorText>
      <HelperText className="text-caption text-pretty">
        {m.onboarding_contact_phone_helper({ length: SMS_CODE_LENGTH })}
      </HelperText>
    </FormField>
  )
}

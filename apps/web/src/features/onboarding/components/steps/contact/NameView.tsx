import { Button, Checkbox, ErrorText, FormField, Label } from '@finobo/ui'
import { type FormEvent, useId, useRef, useState } from 'react'

import { TextField } from '~/components/form/TextField'
import * as m from '~/paraglide/messages.js'

import { nameGaps } from '../../../lib/contact'
import { focusFirstInvalid } from '../../../lib/focus-invalid'
import { trackContactGiven } from '../../../lib/tracking'
import { initialLead, sendInitialLead } from '../../../onboarding.queries'
import { useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingAdvisor } from '../../shell/onboarding-shell-context'
import { StepFooter } from '../../shell/StepFooter'

const TEXT_FIELDS = [
  {
    field: 'firstName',
    label: m.onboarding_contact_first_name,
    error: m.onboarding_contact_first_name_missing,
    autoComplete: 'given-name',
    type: 'text',
  },
  {
    field: 'lastName',
    label: m.onboarding_contact_last_name,
    error: m.onboarding_contact_last_name_missing,
    autoComplete: 'family-name',
    type: 'text',
  },
  {
    field: 'email',
    label: m.onboarding_contact_email,
    error: m.onboarding_contact_email_invalid,
    autoComplete: 'email',
    type: 'email',
  },
] as const

export function NameView({ onContinue }: { onContinue: () => void }) {
  useOnboardingAdvisor(m.onboarding_advisor_contact_name(), 'contact-name')
  const contact = useOnboardingStore((state) => state.contact)
  const attribution = useOnboardingStore((state) => state.attribution)
  const patchContact = useOnboardingStore((state) => state.patchContact)
  // Errors show from the first continue on, so typing never starts with a warning.
  const [tried, setTried] = useState(false)
  const submitted = useRef(false)
  const gaps = tried ? nameGaps(contact) : []

  function submit(event: FormEvent) {
    event.preventDefault()
    setTried(true)
    if (nameGaps(contact).length > 0) return focusFirstInvalid()
    // The view stays submittable while it fades out: a second submit must not count a second contact.
    if (!submitted.current) trackContactGiven(contact)
    submitted.current = true
    void sendInitialLead(initialLead(contact, attribution))
    onContinue()
  }

  return (
    <form
      id="contact-name-form"
      noValidate
      onSubmit={submit}
      className="flex flex-1 flex-col gap-6"
    >
      {/* Desktop: first and last name share a row, as they do on most forms. */}
      <section className="bg-card flex flex-col gap-4 rounded-2xl p-6 lg:grid lg:grid-cols-2">
        <h2 className="text-h5 text-foreground font-bold lg:col-span-2">
          {m.onboarding_contact_title()}
        </h2>
        {TEXT_FIELDS.map(({ field, label, error, autoComplete, type }) => (
          <TextField
            key={field}
            className={type === 'email' ? 'lg:col-span-2' : undefined}
            id={`contact-${field}`}
            label={label()}
            type={type}
            autoComplete={autoComplete}
            autoCapitalize={type === 'email' ? 'off' : 'words'}
            spellCheck={type === 'email' ? false : undefined}
            value={contact[field]}
            onChange={(value) => patchContact({ [field]: value })}
            hasError={gaps.includes(field)}
            errorMessage={error()}
          />
        ))}
        <ConsentField
          checked={contact.consent}
          invalid={gaps.includes('consent')}
          onChange={(consent) => patchContact({ consent })}
        />
      </section>
      <StepFooter>
        <Button type="submit" form="contact-name-form" size="lg" className="w-full">
          {m.onboarding_continue()}
        </Button>
      </StepFooter>
    </form>
  )
}

function ConsentField({
  checked,
  invalid,
  onChange,
}: {
  checked: boolean
  invalid: boolean
  onChange: (checked: boolean) => void
}) {
  // Field.Label names only the hidden input, so the visible checkbox points at the label itself.
  const labelId = useId()
  return (
    <FormField invalid={invalid} className="[--field-gap:--spacing(2)] lg:col-span-2">
      <div className="flex items-start gap-3">
        <Checkbox
          checked={checked}
          onCheckedChange={onChange}
          aria-labelledby={labelId}
          className="mt-0.5"
        />
        <Label id={labelId} className="text-small text-foreground font-normal text-pretty">
          {m.onboarding_contact_consent()}
        </Label>
      </div>
      <ErrorText>{invalid ? m.onboarding_contact_consent_missing() : null}</ErrorText>
    </FormField>
  )
}

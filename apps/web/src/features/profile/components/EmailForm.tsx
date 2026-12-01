import {
  ConfirmEmailChangeRequest,
  UpdateEmailRequest as emailUpdateSchema,
} from '@finobo/api-contracts/generated/zod'
import { Button, ToastDescription, useToast } from '@finobo/ui'
import { useForm } from '@tanstack/react-form'
import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import { TextField } from '~/components/form/TextField'
import {
  confirmCurrentEmailAction,
  confirmEmailChangeAction,
  updateEmailAction,
} from '~/features/auth/auth.actions'
import { AuthMutationError } from '~/features/auth/components/AuthMutationError'
import * as m from '~/paraglide/messages.js'
import { CodeForm } from './CodeForm'

// The flow id is in an httpOnly cookie, so the form submits the code alone.
const codeSchema = ConfirmEmailChangeRequest.omit({ flowId: true })

function EmailAddressForm({
  currentEmail,
  onCodeSent,
}: {
  currentEmail: string | null
  onCodeSent: () => void
}) {
  const emailMutation = useMutation({
    mutationFn: (data: { email: string }) => updateEmailAction(data),
  })

  const form = useForm({
    defaultValues: { email: currentEmail ?? '' },
    validators: { onSubmit: emailUpdateSchema },
    onSubmit: ({ value }) =>
      emailMutation.mutateAsync(value).then((result) => {
        if (!result.error) onCodeSent()
      }),
  })

  return (
    <form
      onSubmit={(e) => {
        e.preventDefault()
        void form.handleSubmit()
      }}
    >
      <p className="mb-4 text-sm font-medium text-foreground">Email address</p>
      <div className="flex gap-3">
        <form.Field name="email">
          {(field) => (
            <TextField
              id="account-email"
              label="Email address"
              type="email"
              autoComplete="email"
              srOnlyLabel
              className="flex-1"
              value={field.state.value}
              onBlur={field.handleBlur}
              onChange={field.handleChange}
              hasError={field.state.meta.errors.length > 0}
              errorMessage="Enter a valid email address."
            />
          )}
        </form.Field>
        <Button
          type="submit"
          variant="outline"
          pending={emailMutation.isPending}
          pendingLabel={m.loading()}
        >
          Update email
        </Button>
      </div>
      <AuthMutationError
        code={emailMutation.data?.error}
        failed={emailMutation.isError}
        className="mt-2"
      />
    </form>
  )
}

// The API proves the current address first, then the new one.
type EmailChangeStage = 'address' | 'current' | 'new'

const CODE_STEPS = {
  current: {
    confirm: confirmCurrentEmailAction,
    sent: m.profile_email_change_current_code_sent,
    confirmLabel: m.profile_email_change_confirm_current,
  },
  new: {
    confirm: confirmEmailChangeAction,
    sent: m.profile_email_change_code_sent,
    confirmLabel: m.profile_email_change_confirm,
  },
} as const

// Sibling forms, because nested forms are not valid HTML.
export function EmailForm({ currentEmail }: { currentEmail: string | null }) {
  const [stage, setStage] = useState<EmailChangeStage>('address')
  // Each send opens a new flow, so the code form remounts even when the stage stays 'current'.
  const [sends, setSends] = useState(0)
  const toast = useToast()

  return (
    <>
      <EmailAddressForm
        currentEmail={currentEmail}
        onCodeSent={() => {
          setStage('current')
          setSends((count) => count + 1)
        }}
      />
      {stage !== 'address' && (
        <CodeForm
          key={`${stage}-${sends}`}
          id="email-change-code"
          schema={codeSchema}
          sentText={CODE_STEPS[stage].sent()}
          label={m.profile_email_change_code_label()}
          errorMessage={m.profile_email_change_code_error()}
          confirmLabel={CODE_STEPS[stage].confirmLabel()}
          confirm={CODE_STEPS[stage].confirm}
          onConfirmed={() => {
            if (stage === 'current') {
              setStage('new')
              return
            }
            setStage('address')
            toast({
              variant: 'success',
              content: <ToastDescription>{m.profile_email_changed()}</ToastDescription>,
            })
          }}
        />
      )}
    </>
  )
}
